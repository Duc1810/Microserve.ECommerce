using BuildingBlocks.Messaging.Events;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using Notification.API.Consumers;
using Notification.API.Controllers;
using Notification.API.Email;
using Notification.BLL.Commons.Ports;
using Notification.BLL.Features.Event;
using Notification.Data;

// Run with NOTIFICATION_TEST_POSTGRES pointing to a disposable UTF-8 PostgreSQL database.
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
var connection = Environment.GetEnvironmentVariable("NOTIFICATION_TEST_POSTGRES")
    ?? throw new InvalidOperationException("Set NOTIFICATION_TEST_POSTGRES to a disposable PostgreSQL database.");
var schema = "notification_test_" + Guid.NewGuid().ToString("N");
await using var admin = new NpgsqlConnection(connection);
await admin.OpenAsync();
await new NpgsqlCommand($"CREATE SCHEMA {schema}", admin).ExecuteNonQueryAsync();
try
{

    var testConnection = new NpgsqlConnectionStringBuilder(connection) { SearchPath = schema }.ConnectionString;
    var services = new ServiceCollection();
    services.AddDbContext<ApplicationDbContext>(options => options.UseNpgsql(testConnection).UseSnakeCaseNamingConvention());
    await using var provider = services.BuildServiceProvider();
    await using var scope = provider.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await db.Database.MigrateAsync();
    var queue = new EmailQueue(db);
    var transport = new TestTransport();
    var order = new CreatedEvent
    {
        OrderId = Guid.NewGuid(), UserId = Guid.NewGuid(), Email = "buyer@example.invalid",
        FullName = "Buyer", Price = 120, TotalItem = 2, Title = "Created", Message = "Order created"
    };
    var orderContext = Mock.Of<ConsumeContext<CreatedEvent>>(c => c.Message == order);
    var orderConsumer = new OrderCreatedEmailConsumer(queue);
    await orderConsumer.Consume(orderContext);
    await orderConsumer.Consume(orderContext);
    var orderKey = EmailQueue.Key("order", order.OrderId.ToString());
    Require(await db.EmailDeliveries.CountAsync() == 1, "Duplicate order created two email rows");

    var dispatcher = new Mock<INotificationDispatcher>();
    var inApp = new NotificationCreatedEventConsumer(db, dispatcher.Object);
    await inApp.Consume(orderContext);
    await inApp.Consume(orderContext);
    Require(await db.Carts.CountAsync() == 1, "Duplicate order created two inbox rows");
    dispatcher.Verify(d => d.PushToUserAsync(order.UserId.ToString(),
        It.IsAny<Notification.BLL.Commons.Dtos.NotificationDto>(), It.IsAny<CancellationToken>()), Times.Once);

    var user = new UserCreatedEvent { Email = "user@example.invalid", Token = "t1", Href = "https://example.invalid/t1" };
    var userContext = Mock.Of<ConsumeContext<UserCreatedEvent>>(c => c.Message == user);
    var userConsumer = new UserCreatedEventConsumer(queue);
    await userConsumer.Consume(userContext);
    await userConsumer.Consume(userContext);
    Require(await db.EmailDeliveries.CountAsync() == 2, "Duplicate verification email");

    var controller = new EmailController(queue) { ControllerContext = new() { HttpContext = new DefaultHttpContext() } };
    controller.Request.Headers["Idempotency-Key"] = "same-key";
    var request = new EmailRequestDTO { ToEmail = "api@example.invalid", Subject = "subject", Body = "body" };
    Require(await controller.Send(request, default) is OkObjectResult, "First API submission failed");
    Require(await controller.Send(request, default) is OkObjectResult, "API replay failed");
    request.Body = "changed";
    Require(await controller.Send(request, default) is ConflictResult, "API key mismatch should return 409");
    Require(await db.EmailDeliveries.CountAsync() == 3, "API replay wrote another row");
    Console.WriteLine("PASS migration, duplicate event deliveries, one inbox push, API replay and 409 mismatch");

    using var worker = new EmailDeliveryWorker(provider.GetRequiredService<IServiceScopeFactory>(),
        transport, NullLogger<EmailDeliveryWorker>.Instance);
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
    await worker.StartAsync(timeout.Token);
    try
    {
        await WaitFor(() => db.EmailDeliveries.AsNoTracking().AnyAsync(x =>
            x.Id == orderKey && x.Attempts == 1 && x.Status == "Pending" && x.LastError != null), timeout.Token);
        await db.EmailDeliveries.Where(x => x.Id == orderKey)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.NextAttemptAt, DateTime.UtcNow));
        await WaitFor(async () => await db.EmailDeliveries.CountAsync(x => x.Status == "Sent" && x.Body == "") == 3,
            timeout.Token);
        var delivered = await db.EmailDeliveries.AsNoTracking().SingleAsync(x => x.Id == orderKey);
        Require(delivered.Attempts == 2 && delivered.LastError == null && delivered.SentAt.HasValue, "Retry state is wrong");
        await orderConsumer.Consume(orderContext);
        Require(await db.EmailDeliveries.CountAsync() == 3 && transport.Accepted.Count == 3, "Redelivery duplicated email");
        Console.WriteLine("PASS persisted failure, retry, successful send, payload cleanup and post-send redelivery");
    }
    finally { await worker.StopAsync(CancellationToken.None); }
}
finally
{
    await new NpgsqlCommand($"DROP SCHEMA {schema} CASCADE", admin).ExecuteNonQueryAsync();
}

static async Task WaitFor(Func<Task<bool>> predicate, CancellationToken timeout)
{
    while (!await predicate())
        await Task.Delay(100, timeout);
}

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

sealed class TestTransport : IEmailTransport
{
    public HashSet<string> Accepted { get; } = new();
    public Task SendAsync(EmailDelivery row, CancellationToken ct)
    {
        if (row.Id.StartsWith("order-") && row.Attempts == 1)
            throw new IOException("Injected transient failure");
        if (!Accepted.Add(row.Id)) throw new InvalidOperationException("Duplicate send");
        return Task.CompletedTask;
    }
}
