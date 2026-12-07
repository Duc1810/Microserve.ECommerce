using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using BuildingBlocks.Caching.Configuaration;
using BuildingBlocks.Caching.Services;
using BuildingBlocks.EFCore;
using BuildingBlocks.Messaging.MassTransit;
using BuildingBlocks.Repository;
using Elastic.Clients.Elasticsearch;
using Google.Protobuf.WellKnownTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using product.Infrastructure.Data;
using Production.Application.Commons.Interfaces;
using Production.Application.Commons.Options;
using Production.Application.Features.Consumers.OrderCosumer;
using Production.Infrastructure.Data;
using Production.Infrastructure.Data.Configurations;
using Production.Infrastructure.Services;
using Production.Infrastructure.Services.Embedding;


namespace Production.Infrastructure
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddInfrastructure(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            services.AddCustomDbContext<ApplicationDbContext>(configuration);
            //services.AddScoped<IProductReadReposito, ProductReadRepository>();
            services.AddScoped<CatalogInitialData>();
            services.AddScoped<IUnitOfWork, UnitOfWork>();
            services.AddScoped<DbContext>(provider => provider.GetRequiredService<ApplicationDbContext>());
            services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));
            services.AddRedisConfiguration(configuration);
            services.AddSingleton<IVersionStore, RedisVersionStore>();
            services.AddScoped<Production.Application.Commons.Interfaces.ICacheService, RedisCacheService>();
            services.AddScoped<IElasticsearchService, ElasticsearchService>();
            services.AddScoped<ICatalogVocabularyRefresher, CatalogVocabularyRefresher>();

            services.Configure<SearchOptions>(configuration.GetSection("Search"));
            var elasticsearchUrl = configuration["Elasticsearch:Uri"] ?? "http://localhost:9200";
            services.AddSingleton(sp =>
            {
                var settings = new ElasticsearchClientSettings(new Uri(elasticsearchUrl));
                return new ElasticsearchClient(settings);
            });

            services.AddMessageBroker(
                configuration,
                typeof(ReserveStockConsumer).Assembly
            );
            // bge-m3 runs in-process; the model files are mounted, see scripts/download-model.ps1
            services.Configure<EmbeddingOptions>(configuration.GetSection("Embedding"));
            services.AddSingleton<OnnxEmbeddingService>();
            services.AddSingleton<IEmbeddingService>(sp =>
            {
                var model = sp.GetRequiredService<OnnxEmbeddingService>();
                var options = sp.GetRequiredService<IOptions<EmbeddingOptions>>();
                return options.Value.QueryCacheSize > 0 ? new CachedEmbeddingService(model, options) : model;
            });

            // the reranker model (570 MB) is loaded only when switched on
            services.Configure<RerankOptions>(configuration.GetSection("Search:Rerank"));
            if (configuration.GetValue<bool>("Search:Rerank:Enabled"))
                services.AddSingleton<IReranker, OnnxReranker>();
            else
                services.AddSingleton<IReranker, NoReranker>();

            //register s3 service
            services.Configure<S3Options>(configuration.GetSection("AWS"));
            services.AddSingleton<IAmazonS3>(sp =>
            {
                var options = sp.GetRequiredService<IOptions<S3Options>>().Value;
                var credentials = new BasicAWSCredentials(options.AccessKey, options.SecretKey);
                var region = RegionEndpoint.GetBySystemName(options.Region);

                return new AmazonS3Client(credentials, region);
            });

            services.AddScoped<IS3StorageService, S3StorageService>();
            services.AddScoped<IS3MultipartUploadService, S3StorageService>();
            services.AddScoped<IProductRepository, ProductRepository>();

            //data seeder
            services.AddScoped<ProductSeeder>();


            return services;
        }

        public static async Task SeedAsync(this IServiceProvider services)
        {
            using var scope = services.CreateScope();
            var initial = scope.ServiceProvider.GetRequiredService<CatalogInitialData>();
            await initial.PopulateAsync();
        }
    }
}

