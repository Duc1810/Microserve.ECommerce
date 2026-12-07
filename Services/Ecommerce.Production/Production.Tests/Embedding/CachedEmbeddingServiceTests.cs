using Microsoft.Extensions.Options;
using Production.Application.Commons.Interfaces;
using Production.Application.Commons.Options;
using Production.Infrastructure.Services.Embedding;
using Xunit;

namespace Production.Tests.Embedding;

public class CachedEmbeddingServiceTests
{
    private sealed class CountingEmbedding : IEmbeddingService
    {
        public int QueryCalls { get; private set; }
        public bool Fail { get; set; }
        public int Dimensions => 2;

        public Task<float[]> GetDocumentVectorAsync(string text, CancellationToken cancellationToken = default) =>
            Task.FromResult(new[] { 1f, 0f });

        public Task<float[]> GetQueryVectorAsync(string text, CancellationToken cancellationToken = default)
        {
            QueryCalls++;
            return Task.FromResult(Fail ? Array.Empty<float>() : new[] { text.Length, 1f });
        }

        public Task<bool> IsHealthyAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private static CachedEmbeddingService Create(CountingEmbedding inner) =>
        new(inner, Options.Create(new EmbeddingOptions { QueryCacheSize = 10, QueryCacheMinutes = 10 }));

    [Fact]
    public async Task Same_query_is_embedded_once()
    {
        var inner = new CountingEmbedding();
        using var cached = Create(inner);

        var first = await cached.GetQueryVectorAsync("vang đỏ");
        var second = await cached.GetQueryVectorAsync("vang đỏ");

        Assert.Equal(1, inner.QueryCalls);
        Assert.Same(first, second);
    }

    [Fact]
    public async Task Different_queries_are_not_mixed_up()
    {
        var inner = new CountingEmbedding();
        using var cached = Create(inner);

        var red = await cached.GetQueryVectorAsync("vang đỏ");
        var sake = await cached.GetQueryVectorAsync("sake");

        Assert.Equal(2, inner.QueryCalls);
        Assert.NotEqual(red, sake);
    }

    [Fact]
    public async Task Failed_embedding_is_retried_not_remembered()
    {
        var inner = new CountingEmbedding { Fail = true };
        using var cached = Create(inner);

        Assert.Empty(await cached.GetQueryVectorAsync("sake"));
        inner.Fail = false;
        Assert.NotEmpty(await cached.GetQueryVectorAsync("sake"));
        Assert.Equal(2, inner.QueryCalls);
    }
}
