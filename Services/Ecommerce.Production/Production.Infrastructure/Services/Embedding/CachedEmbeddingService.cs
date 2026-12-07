using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Production.Application.Commons.Interfaces;
using Production.Application.Commons.Options;

namespace Production.Infrastructure.Services.Embedding;

/// <summary>
/// Decorator that remembers query vectors. Shoppers repeat the same few searches ("vang đỏ", "sake"),
/// and embedding one costs 100-250 ms of CPU while a cache hit costs microseconds.
/// Document vectors are not cached: each is computed once per sync.
/// </summary>
public sealed class CachedEmbeddingService : IEmbeddingService, IDisposable
{
    private readonly IEmbeddingService _inner;
    private readonly MemoryCache _cache;
    private readonly TimeSpan _lifetime;

    public CachedEmbeddingService(IEmbeddingService inner, IOptions<EmbeddingOptions> options)
    {
        _inner = inner;
        var o = options.Value;
        _cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = Math.Max(1, o.QueryCacheSize) });
        _lifetime = TimeSpan.FromMinutes(o.QueryCacheMinutes);
    }

    public int Dimensions => _inner.Dimensions;

    public Task<float[]> GetDocumentVectorAsync(string text, CancellationToken cancellationToken = default) =>
        _inner.GetDocumentVectorAsync(text, cancellationToken);

    public async Task<float[]> GetQueryVectorAsync(string text, CancellationToken cancellationToken = default)
    {
        if (_cache.TryGetValue(text, out float[]? cached)) return cached!;

        var vector = await _inner.GetQueryVectorAsync(text, cancellationToken);
        // a failed embedding (empty) must be retried next time, not remembered
        if (vector.Length > 0)
            _cache.Set(text, vector, new MemoryCacheEntryOptions { Size = 1, SlidingExpiration = _lifetime });
        return vector;
    }

    public Task<bool> IsHealthyAsync(CancellationToken cancellationToken = default) =>
        _inner.IsHealthyAsync(cancellationToken);

    public void Dispose() => _cache.Dispose();
}
