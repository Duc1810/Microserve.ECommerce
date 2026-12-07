using Production.Domain.Entities;
using ProductEntity = Production.Domain.Entities.Product;
using Production.Application.Search;

namespace Production.Application.Commons.Interfaces;

/// <param name="Region">Words that must all appear in the region, e.g. "bordeaux" or "rhone".</param>
/// <param name="Grape">Words that must all appear in the grape varieties, e.g. "merlot".</param>
public record SearchFilter(
    string? Category = null,
    decimal? MinPrice = null,
    decimal? MaxPrice = null,
    bool InStockOnly = false,
    decimal? MinAlcohol = null,
    decimal? MaxAlcohol = null,
    string? Region = null,
    string? Grape = null,
    bool MinPriceExclusive = false, bool MaxPriceExclusive = false, bool MinAlcoholExclusive = false, bool MaxAlcoholExclusive = false);

/// <summary>Thrown when the search engine cannot answer. It is not the same thing as "no results".</summary>
public class SearchUnavailableException : Exception
{
    public SearchUnavailableException(string message) : base(message) { }
}

public interface IElasticsearchService
{
    Task InitialIndexAsync(CancellationToken cancellationToken = default);
    Task IndexProductAsync(ProductEntity product, CancellationToken cancellationToken = default);
    Task BulkIndexProductDocumentAsync(IReadOnlyCollection<ProductDocument> products, CancellationToken cancellationToken = default);
    Task<long> DeleteIndexedBeforeAsync(DateTime cutoffUtc, CancellationToken cancellationToken = default);

    Task<(List<ProductDocument> Products, long TotalCount)> SearchProductsAsync(
        string? searchTerm, SearchFilter filter, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>Runs a query plan: BM25 + kNN (+ category list) fused with weighted RRF, pinned products first.</summary>
    Task<(List<ProductSearchResult> Products, long TotalCount)> HyridSearchProductsAsync(
        QueryPlan plan, float[]? queryVector, SearchFilter filter, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<List<string>> GetSuggestionsAsync(string prefix, int limit = 10, CancellationToken cancellationToken = default);
    Task DeleteProductAsync(Guid productId, CancellationToken cancellationToken = default);
    Task UpdateProductAsync(ProductEntity product, CancellationToken cancellationToken = default);
    Task<Dictionary<string, long>> GetCategoryAggregationsAsync(CancellationToken cancellationToken = default);
}
