using Production.Application.Commons.Interfaces;
using System.Diagnostics;
using Production.Application.Search;

namespace Production.Application.Features.Queries.HyridSearchProduct;

public class HyridSearchQueryHandler : IQueryHandler<HyridSearchProductsQuery, Result<SearchResponseDto>>
{
    // fused candidates are capped, so deeper pages would always be empty
    private const int MaxPageSize = 50;

    private readonly IElasticsearchService _elasticsearchService;
    private readonly IEmbeddingService _embeddingService;
    private readonly IQueryAnalyzer _queryAnalyzer;
    private readonly IMapper _mapper;
    private readonly ILogger<HyridSearchQueryHandler> _logger;

    public HyridSearchQueryHandler(IElasticsearchService elasticsearchService, ILogger<HyridSearchQueryHandler> logger,
        IEmbeddingService embeddingService, IQueryAnalyzer queryAnalyzer, IMapper mapper)
    {
        _elasticsearchService = elasticsearchService;
        _logger = logger;
        _embeddingService = embeddingService;
        _queryAnalyzer = queryAnalyzer;
        _mapper = mapper;
    }

    public async Task<Result<SearchResponseDto>> Handle(HyridSearchProductsQuery request, CancellationToken cancellationToken)
    {
        var keyword = request.Keyword?.Trim();
        if (string.IsNullOrEmpty(keyword) || keyword.Length > 200
            || request.Page < 1 || request.Page > 200 || request.PageSize < 1 || request.PageSize > MaxPageSize)
        {
            return Result<SearchResponseDto>.ResponseError(
                code: ErrorCodes.BadRequest,
                message: $"keyword must be 1-200 characters, page 1-200, pageSize 1-{MaxPageSize}",
                status: HttpStatusCode.BadRequest);
        }

        try
        {
            var timer = Stopwatch.StartNew();
            var plan = _queryAnalyzer.Analyze(keyword) with { PreferEnglish = IsEnglish(request.Lang) };
            var analyzeMs = timer.ElapsedMilliseconds;

            var vector = Array.Empty<float>();
            if (plan.Weights.Vector > 0)
            {
                // restored text plus synonym expansions: "ruou vang do" embeds badly, "rượu vang đỏ" does not
                vector = await _embeddingService.GetQueryVectorAsync(plan.VectorText, cancellationToken);
                if (vector.Length == 0)
                    _logger.LogWarning("No embedding for '{Keyword}', answering with keyword search only", keyword);
            }
            var embedMs = timer.ElapsedMilliseconds - analyzeMs;

            var fromWords = plan.Filter ?? QueryFilter.None;
            var filter = BuildFilter(request, fromWords);
            var queryVector = vector.Length > 0 ? vector : null;
            var (products, totalCount) = await _elasticsearchService.HyridSearchProductsAsync(
                plan, queryVector, filter, request.Page, request.PageSize, cancellationToken);

            var matchLevel = MatchLevelOf(products, totalCount);
            string? fallbackReason = matchLevel switch
            {
                "partial" => "No product has every key word; showing products with some of them",
                "related" => "Nothing in the catalog matches; at most similar products are shown",
                _ => null
            };
            var totalMs = timer.ElapsedMilliseconds;

            // one structured line per search: the source for zero-result analysis, new golden-set queries
            // and latency work (which step is slow: analyze, embed, or Elasticsearch + gating)
            _logger.Log(totalCount == 0 ? LogLevel.Warning : LogLevel.Information,
                "Search {Query} type={QueryType} restored={Restored} category={Category} pinned={Pinned} results={Results} " +
                "analyzeMs={AnalyzeMs} embedMs={EmbedMs} searchMs={SearchMs} totalMs={TotalMs} reasons={Reasons}",
                keyword, plan.Type, plan.RestoredText, plan.CategoryName, plan.PinnedIds.Count, totalCount,
                analyzeMs, embedMs, totalMs - analyzeMs - embedMs, totalMs, string.Join("; ", plan.Reasons));

            return Result<SearchResponseDto>.ResponseSuccess(new SearchResponseDto
            {
                Products = ToItems(products, plan.PreferEnglish),
                TotalCount = totalCount,
                Page = request.Page,
                PageSize = request.PageSize,
                TotalPages = (int)Math.Ceiling((double)totalCount / request.PageSize),
                Query = keyword,
                Mode = vector.Length > 0 ? "hybrid" : "keyword",
                QueryType = plan.Type.ToString(),
                RestoredQuery = plan.RestoredText,
                MatchLevel = matchLevel,
                FallbackReason = fallbackReason,
                // the filters really applied, including those read from the words ("dưới 13 độ")
                Filters = new SearchFiltersDto
                {
                    Category = filter.Category,
                    MinPrice = filter.MinPrice,
                    MaxPrice = filter.MaxPrice,
                    InStockOnly = request.InStock,
                    MinAlcohol = filter.MinAlcohol,
                    MaxAlcohol = filter.MaxAlcohol,
                    MinPriceExclusive = filter.MinPriceExclusive,
                    MaxPriceExclusive = filter.MaxPriceExclusive,
                    MinAlcoholExclusive = filter.MinAlcoholExclusive,
                    MaxAlcoholExclusive = filter.MaxAlcoholExclusive,
                    Region = filter.Region,
                    Grape = filter.Grape
                }
            });
        }
        catch (SearchUnavailableException ex)
        {
            _logger.LogError(ex, "Search engine unavailable for keyword '{Keyword}'", keyword);
            return Result<SearchResponseDto>.ResponseError(
                code: ErrorCodes.ServiceUnavailable,
                message: "Search is temporarily unavailable",
                status: HttpStatusCode.ServiceUnavailable);
        }
    }

    private static bool IsEnglish(string? lang) => string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase);

    private static string MatchLevelOf(IReadOnlyCollection<ProductSearchResult> products, long totalCount) =>
        totalCount == 0 ? "related"
        : products.Any(p => p.Partial) ? "partial"
        : "exact";

    /// <summary>English readers get the English name when the product has one.</summary>
    private List<ProductSearchItemDto> ToItems(List<ProductSearchResult> products, bool preferEnglish)
    {
        var items = _mapper.Map<List<ProductSearchItemDto>>(products);
        if (!preferEnglish) return items;

        for (var i = 0; i < items.Count; i++)
            if (!string.IsNullOrWhiteSpace(products[i].Product.NameEn))
                items[i].Product.Name = products[i].Product.NameEn!;
        return items;
    }

    /// <summary>Limits passed to the API win over limits read from the words, which only fill the gaps.</summary>
    private static SearchFilter BuildFilter(HyridSearchProductsQuery request, QueryFilter fromWords) => new(
        request.Category,
        request.MinPrice ?? fromWords.MinPrice,
        request.MaxPrice ?? fromWords.MaxPrice,
        request.InStock == true,
        request.MinAlcohol ?? fromWords.MinAlcohol,
        request.MaxAlcohol ?? fromWords.MaxAlcohol,
        request.Region,
        request.Grape,
        request.MinPrice is null && fromWords.MinPriceExclusive,
        request.MaxPrice is null && fromWords.MaxPriceExclusive,
        request.MinAlcohol is null && fromWords.MinAlcoholExclusive,
        request.MaxAlcohol is null && fromWords.MaxAlcoholExclusive);
}
