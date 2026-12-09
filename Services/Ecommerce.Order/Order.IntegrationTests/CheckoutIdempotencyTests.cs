using System.Net;
using BuildingBlocks.Repository;
using BuildingBlocks.Results;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Order.Application.Abstractions;
using Order.Application.Dtos;
using Order.Application.Features.Commands.CheckoutOrder;
using Order.Infrastructure.Data;
using Xunit;

namespace Order.IntegrationTests;

public class CheckoutIdempotencyTests
{
    [Fact]
    public async Task Concurrent_requests_commit_one_order_and_outbox_message_and_replay_after_eviction()
    {
        // Supply an isolated PostgreSQL database and Redis instance.
        var postgres = Environment.GetEnvironmentVariable("ORDER_TEST_POSTGRES")
            ?? throw new InvalidOperationException("Set ORDER_TEST_POSTGRES to an isolated test database.");
        var redis = Environment.GetEnvironmentVariable("ORDER_TEST_REDIS")
            ?? throw new InvalidOperationException("Set ORDER_TEST_REDIS to an isolated Redis endpoint.");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(o => o.UseNpgsql(postgres));
        services.AddScoped<DbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<CheckoutHandler>();
        var cart = new SingleReadCart();
        services.AddSingleton<ICartServiceClient>(cart);
        services.AddStackExchangeRedisCache(o => o.Configuration = redis);
        services.AddMassTransit(x =>
        {
            x.AddEntityFrameworkOutbox<ApplicationDbContext>(o =>
            {
                o.UsePostgres();
                o.UseBusOutbox();
            });
            x.UsingInMemory();
        });

        await using var provider = services.BuildServiceProvider();
        await using var verificationScope = provider.CreateAsyncScope();
        var db = verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync();
        Assert.False(db.Database.HasPendingModelChanges());

        var customer = Guid.NewGuid();
        var address = new AddressDto("Alice", $"{customer:N}@test.dev", "1 Main", "CA", "12345");
        var command = new CheckoutCommand(new CheckoutRequest(customer, address, "purchase"), Guid.NewGuid());
        async Task<Result<CheckoutReceipt>> Run(CheckoutCommand request)
        {
            await using var scope = provider.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<CheckoutHandler>().Handle(request, default);
        }

        var attempts = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Run(command)));
        Assert.All(attempts, result => Assert.True(result.IsSuccess));
        var first = Assert.Single(attempts.Select(a => a.Value).Distinct())!;
        Assert.Equal(200, first.StatusCode);
        var order = await db.Orders.SingleAsync(o => o.CustomerId == customer);
        Assert.Contains(order.Id.ToString(), first.Body);
        var events = await db.Set<MassTransit.EntityFrameworkCoreIntegration.OutboxMessage>()
            .Where(m => m.Body.Contains(order.Id.ToString())).Select(m => m.MessageType).ToListAsync();
        Assert.Equal(2, events.Count);
        Assert.Single(events, type => type.Contains("IOrderSubmittedEvent"));
        Assert.Single(events, type => type.Contains("CreatedEvent"));
        var cache = provider.GetRequiredService<IDistributedCache>();
        var cacheKey = $"order:checkout:v1:{customer:N}:{command.IdempotencyKey:N}";
        Assert.NotNull(await cache.GetStringAsync(cacheKey));
        var changed = command with { Request = command.Request with { OrderName = "changed" } };
        Assert.Equal(HttpStatusCode.Conflict, (await Run(changed)).Error!.Value.StatusCode);
        await cache.RemoveAsync(cacheKey);
        Assert.Equal(HttpStatusCode.Conflict, (await Run(changed)).Error!.Value.StatusCode);
        await cache.RemoveAsync(cacheKey);
        Assert.Equal(first, (await Run(command)).Value);
        Assert.Equal(1, cart.Reads);
    }

    private sealed class SingleReadCart : ICartServiceClient
    {
        public int Reads;
        public Task<Result<CartResponse>> GetCartByUserIdAsync(Guid userId, CancellationToken cancellationToken)
        {
            Assert.Equal(1, Interlocked.Increment(ref Reads));
            var item = new CartItemDto(Guid.NewGuid(), "item", "blue", 10m, 1);
            return Task.FromResult(Result<CartResponse>.ResponseSuccess(new CartResponse("Alice", [item], 10m)));
        }
    }
}
