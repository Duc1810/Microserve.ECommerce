using MediatR;
using Production.Application.Commons.Interfaces;

namespace Production.Application.Features.Queries.GetSearchProduct;
public class SearchProductsQueryHandler : IQueryHandler<SearchProductsQuery, Result<SearchResponseDto>>
{
    private readonly IElasticsearchService _elasticsearchService;
    private readonly ILogger<SearchProductsQueryHandler> _logger;
    private readonly IMapper _mapper;

    public SearchProductsQueryHandler(IElasticsearchService elasticsearchService, ILogger<SearchProductsQueryHandler> logger, IMapper mapper)
    {
        _elasticsearchService = elasticsearchService;
        _logger = logger;
        _mapper = mapper;
    }

    public async Task<Result<SearchResponseDto>> Handle(SearchProductsQuery request, CancellationToken cancellationToken)
    {
        // from + size above 10 000 is rejected by Elasticsearch
        if (request.Page < 1 || request.PageSize < 1 || request.PageSize > 100 || (long)request.Page * request.PageSize > 10_000)
        {
            return Result<SearchResponseDto>.ResponseError(
                code: ErrorCodes.BadRequest,
                message: "page must be >= 1, pageSize 1-100, and page * pageSize <= 10000",
                status: HttpStatusCode.BadRequest);
        }

        try
        {
            var filter = new SearchFilter(request.Category, request.MinPrice, request.MaxPrice, request.InStock == true);
            var (products, totalCount) = await _elasticsearchService.SearchProductsAsync(
                request.Query, filter, request.Page, request.PageSize, cancellationToken);

            var productsDto = _mapper.Map<List<ProductDto>>(products);

            var searchResponsDto = new SearchResponseDto
            {
                Products = productsDto,
                TotalCount = totalCount,
                Page = request.Page,
                PageSize = request.PageSize,
                TotalPages = (int)Math.Ceiling((double)totalCount / request.PageSize),
                Query = request.Query,
                Filters = new SearchFiltersDto
                {
                    Category = request.Category,
                    MinPrice = request.MinPrice,
                    MaxPrice = request.MaxPrice,
                    InStockOnly = request.InStock
                }
            };

            return Result<SearchResponseDto>.ResponseSuccess(searchResponsDto);

        }
        catch (SearchUnavailableException ex)
        {
            _logger.LogError(ex, "Search engine unavailable");
            return Result<SearchResponseDto>.ResponseError(
                code: ErrorCodes.ServiceUnavailable,
                message: "Search is temporarily unavailable",
                status: HttpStatusCode.ServiceUnavailable);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"[{nameof(Handle)}] unexpected_error");
            return Result<SearchResponseDto>.ResponseError(
                code: ErrorCodes.InternalError,
                message: ErrorMessages.InternalServerError,
                status: HttpStatusCode.InternalServerError
            );
        }
    }
}

