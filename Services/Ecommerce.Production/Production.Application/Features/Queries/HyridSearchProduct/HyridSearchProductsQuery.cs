namespace Production.Application.Features.Queries.HyridSearchProduct;

public record HyridSearchProductsQuery(
    string Keyword,
    string? Category = null,
    decimal? MinPrice = null,
    decimal? MaxPrice = null,
    bool? InStock = null,
    int Page = 1,
    int PageSize = 20,
    decimal? MinAlcohol = null,
    decimal? MaxAlcohol = null,
    string? Region = null,
    string? Grape = null,
    string Lang = "vi"
) : IQuery<Result<SearchResponseDto>>;

public class SearchResponseDto
{
    public List<ProductSearchItemDto> Products { get; set; } = new();
    public long TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalPages { get; set; }
    public string? Query { get; set; }
    /// <summary>"hybrid", or "keyword" when no embedding was available.</summary>
    public string Mode { get; set; } = "hybrid";
    /// <summary>How the query was understood: Sku, Category, Name or Free.</summary>
    public string QueryType { get; set; } = string.Empty;
    /// <summary>The query with diacritics restored, e.g. "sake duc" -> "sake đục".</summary>
    public string RestoredQuery { get; set; } = string.Empty;
    /// <summary>"exact" when products really match, "related" when none did and these are only nearby suggestions.</summary>
    /// <summary>
    /// How strict the answer is, from the first step of the fallback ladder that found products:
    /// "exact", "partial" (only some key terms), "relaxed_filters" (limits read from the words dropped),
    /// "related" (nothing really matched; at most nearby suggestions).
    /// </summary>
    public string MatchLevel { get; set; } = "exact";
    /// <summary>Why the answer is not exact, in words a shop can show; null when it is.</summary>
    public string? FallbackReason { get; set; }
    public SearchFiltersDto Filters { get; set; } = new();
}

public class SearchFiltersDto
{
    public bool MinPriceExclusive { get; set; }
    public bool MaxPriceExclusive { get; set; }
    public bool MinAlcoholExclusive { get; set; }
    public bool MaxAlcoholExclusive { get; set; }
    public string? Category { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public bool? InStockOnly { get; set; }
    public decimal? MinAlcohol { get; set; }
    public decimal? MaxAlcohol { get; set; }
    public string? Region { get; set; }
    public string? Grape { get; set; }
}
