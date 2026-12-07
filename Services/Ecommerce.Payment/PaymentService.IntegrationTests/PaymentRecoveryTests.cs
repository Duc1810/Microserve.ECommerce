using BuildingBlocks.Commands;
using BuildingBlocks.Results;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PaymentService.Consumers;
using PaymentService.Data;
using PaymentService.Service;
using PaymentService.Services;
using PayOS.Models.Webhooks;
using Xunit;

namespace PaymentService.IntegrationTests;

public sealed class PaymentRecoveryTests
{
    [PostgresFact]
    public async Task Duplicate_commands_and_lost_provider_response_share_one_link()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("PAYMENT_TEST_POSTGRES")
            ?? throw new InvalidOperationException("Set PAYMENT_TEST_POSTGRES to a disposable PostgreSQL server"));
        connection.Database = $"payment_test_{Guid.NewGuid():N}";
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions<PayOSConfig>();
        services.AddDbContext<PaymentDbContext>(options => options.UseNpgsql(connection.ConnectionString).UseSnakeCaseNamingConvention());
        var fake = new FakeProvider();
        services.AddSingleton<IPayOSService>(fake);
        var received = new TaskCompletionSource<(Guid? MessageId, string Url)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var failed = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        services.AddMassTransit(x =>
        {
            x.AddConsumer<ProcessPaymentConsumer>();
            x.UsingInMemory((ctx, cfg) =>
            {
                cfg.ReceiveEndpoint("payment-results", endpoint =>
                {
                    endpoint.Handler<IPaymentLinkCreatedEvent>(context =>
                    {
                        received.TrySetResult((context.MessageId, context.Message.PaymentUrl));
                        return Task.CompletedTask;
                    });
                    endpoint.Handler<IPaymentFailedEvent>(context =>
                    {
                        failed.TrySetResult(context.Message.OrderId);
                        return Task.CompletedTask;
                    });
                });
                cfg.ConfigureEndpoints(ctx);
            });
        });
        await using var root = services.BuildServiceProvider();
        using var scope = root.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
        await db.Database.EnsureCreatedAsync();
        try
        {
            using var stream = typeof(PaymentDbContext).Assembly.GetManifestResourceStream("PaymentService.PaymentAttempts.sql")!;
            using var reader = new StreamReader(stream);
            var migration = await reader.ReadToEndAsync();
            await db.Database.ExecuteSqlRawAsync(migration);
            await db.Database.ExecuteSqlRawAsync(migration);
            var bus = root.GetRequiredService<IBusControl>();
            await bus.StartAsync();
            using var worker = ActivatorUtilities.CreateInstance<PaymentAttemptWorker>(root);
            try
            {
                var order = Guid.NewGuid();
                await Task.WhenAll(Enumerable.Range(0, 16).Select(_ =>
                    bus.Publish<IProcessPaymentCommand>(new { OrderId = order, Amount = 1000m, UserId = "test", PaymentMethodId = "test" })));
                await worker.StartAsync(default);
                await fake.Accepted.Task.WaitAsync(TimeSpan.FromSeconds(30));
                Assert.Equal("unknown", await db.Database.SqlQuery<string>($"SELECT state AS \"Value\" FROM payment_attempts WHERE order_id = {order}").SingleAsync());
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE payment_attempts SET available_at = now() WHERE order_id = {order}");
                await fake.Missing.Task.WaitAsync(TimeSpan.FromSeconds(30));
                Assert.Equal(1, fake.Creates);
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE payment_attempts SET available_at = now() WHERE order_id = {order}");
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                while (!await db.Database.SqlQuery<bool>($"SELECT published AS \"Value\" FROM payment_attempts WHERE order_id = {order}").SingleAsync(deadline.Token))
                    await Task.Delay(100, deadline.Token);
                Assert.Equal(1, fake.Creates);
                Assert.Equal(2, fake.Lookups);
                var message = await received.Task.WaitAsync(deadline.Token);
                var messageId = await db.Database.SqlQuery<Guid>($"SELECT message_id AS \"Value\" FROM payment_attempts WHERE order_id = {order}").SingleAsync();
                Assert.Equal(messageId, message.MessageId);
                Assert.Equal("https://checkout.test/link", message.Url);
                var invalidOrder = Guid.NewGuid();
                await bus.Publish<IProcessPaymentCommand>(new { OrderId = invalidOrder, Amount = 10.25m, UserId = "test", PaymentMethodId = "test" });
                Assert.Equal(invalidOrder, await failed.Task.WaitAsync(deadline.Token));
                Assert.Equal(1, fake.Creates);
                Assert.Equal("https://checkout.test/link", await db.Database.SqlQuery<string>($"SELECT checkout_url AS \"Value\" FROM payment_attempts WHERE order_id = {order}").SingleAsync());
            }
            finally
            {
                await worker.StopAsync(default);
                await bus.StopAsync();
            }
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class FakeProvider : IPayOSService
    {
        public TaskCompletionSource Accepted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Missing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Creates;
        public int Lookups;
        private long _code;
        public Task<string> CreatePaymentLinkAsync(long orderCode, decimal amount, string description,
            string returnUrl, string cancelUrl, CancellationToken token = default)
        {
            Interlocked.Increment(ref Creates);
            _code = orderCode;
            Accepted.TrySetResult();
            throw new TimeoutException("Provider accepted the link before the response was lost");
        }

        public Task<string?> FindPaymentLinkAsync(long orderCode, decimal amount, CancellationToken token)
        {
            Assert.Equal(_code, orderCode);
            if (Interlocked.Increment(ref Lookups) == 1)
            {
                Missing.TrySetResult();
                return Task.FromResult<string?>(null);
            }
            return Task.FromResult<string?>("https://checkout.test/link");
        }

        public Task<Result<bool>> ProcessWebhookAsync(Webhook webhook) => throw new NotSupportedException();
    }
}

internal sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PAYMENT_TEST_POSTGRES")))
            Skip = "Set PAYMENT_TEST_POSTGRES to a disposable PostgreSQL server";
    }
}
