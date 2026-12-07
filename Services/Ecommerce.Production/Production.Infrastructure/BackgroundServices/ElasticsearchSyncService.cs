using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using product.Infrastructure.Data;
using Production.Application.Commons.Interfaces;
using Production.Domain.Entities;

namespace Production.Infrastructure.BackgroundServices
{
    /// <summary>
    /// Full rebuild of the search index from the database. Fine for a small catalogue;
    /// a large one needs change events instead (see docs/search-design.md).
    /// </summary>
    public class ElasticsearchSyncService : BackgroundService
    {
        private const int BatchSize = 200;
        private const int EmbeddingParallelism = 4;

        private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan SyncInterval = TimeSpan.FromMinutes(30);
        private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(1);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<ElasticsearchSyncService> _logger;

        public ElasticsearchSyncService(IServiceScopeFactory scopeFactory, ILogger<ElasticsearchSyncService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Delay(StartupDelay, stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                var delay = SyncInterval;
                try
                {
                    if (!await SyncAsync(stoppingToken)) delay = RetryDelay;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Elasticsearch sync failed");
                    delay = RetryDelay;
                }

                _logger.LogInformation("Next Elasticsearch sync in {Minutes} minutes", delay.TotalMinutes);
                await Task.Delay(delay, stoppingToken);
            }
        }

        /// <returns>false when some products could not be embedded and should be retried soon.</returns>
        private async Task<bool> SyncAsync(CancellationToken cancellationToken)
        {
            using var scope = _scopeFactory.CreateScope();
            var search = scope.ServiceProvider.GetRequiredService<IElasticsearchService>();
            var embedding = scope.ServiceProvider.GetRequiredService<IEmbeddingService>();
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            // before touching Elasticsearch, so query understanding stays current even when the index is down
            await scope.ServiceProvider.GetRequiredService<ICatalogVocabularyRefresher>().RefreshAsync(cancellationToken);

            await search.InitialIndexAsync(cancellationToken);

            var startedAt = DateTime.UtcNow;
            int indexed = 0, withoutVector = 0;

            while (true)
            {
                var products = await dbContext.Products
                    .AsNoTracking()
                    .Include(p => p.Brand)
                    .Include(p => p.Variants)
                    .Include(p => p.Attributes).ThenInclude(a => a.Attribute)
                    .Include(p => p.Tags).ThenInclude(t => t.Tag)
                    .AsSplitQuery() // one query per collection instead of a row explosion
                    .OrderBy(p => p.Id)
                    .Skip(indexed)
                    .Take(BatchSize)
                    .ToListAsync(cancellationToken);

                if (products.Count == 0) break;

                var documents = products.Select(p => ProductDocument.FromProduct(p)).ToList();

                await Parallel.ForEachAsync(
                    documents,
                    new ParallelOptions { MaxDegreeOfParallelism = EmbeddingParallelism, CancellationToken = cancellationToken },
                    async (document, ct) =>
                    {
                        var vector = await embedding.GetDocumentVectorAsync(document.SemanticText, ct);
                        // dense_vector rejects an empty array: leave it null so keyword search still works
                        if (vector.Length > 0) document.Vector = vector;
                        else Interlocked.Increment(ref withoutVector);
                    });

                await search.BulkIndexProductDocumentAsync(documents, cancellationToken);
                indexed += products.Count;
            }

            // Reached only when every batch was written: what was not rewritten no longer exists.
            var removed = indexed > 0 ? await search.DeleteIndexedBeforeAsync(startedAt, cancellationToken) : 0;

            _logger.LogInformation(
                "Elasticsearch sync done: {Indexed} indexed, {WithoutVector} without vector, {Removed} stale removed",
                indexed, withoutVector, removed);

            return withoutVector == 0;
        }
    }
}
