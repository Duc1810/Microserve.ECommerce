using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using BuildingBlocks.Commands;
using Order.Application.Abstractions;
using OrderSubmittedItem = BuildingBlocks.Commands.OrderItemDto;

namespace Order.Application.Features.Commands.CheckoutOrder;

public class CheckoutHandler : ICommandHandler<CheckoutCommand, Result<CheckoutReceipt>>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ICartServiceClient _cartServiceClient;
    private readonly IPublishEndpoint _publishEndpoint;
    private readonly ISendEndpointProvider _notificationSendEndpointProvider;
    private readonly DbContext _databaseContext;
    private readonly CheckoutReceiptCache _checkoutReceiptCache;
    private readonly ILogger<CheckoutHandler> _logger;

    public CheckoutHandler(
        ICartServiceClient cartServiceClient,
        IPublishEndpoint publishEndpoint,
        ISendEndpointProvider notificationSendEndpointProvider,
        DbContext databaseContext,
        CheckoutReceiptCache checkoutReceiptCache,
        ILogger<CheckoutHandler> logger)
    {
        _cartServiceClient = cartServiceClient;
        _publishEndpoint = publishEndpoint;
        _notificationSendEndpointProvider = notificationSendEndpointProvider;
        _databaseContext = databaseContext;
        _checkoutReceiptCache = checkoutReceiptCache;
        _logger = logger;
    }

    public async Task<Result<CheckoutReceipt>> Handle(CheckoutCommand command, CancellationToken cancellationToken)
    {
        // Bind this idempotency key to the submitted body using the existing v1 serialization.
        var cacheKey = CheckoutReceiptCache.BuildKey(command.Request.CustomerId, command.IdempotencyKey);
        var requestBytes = JsonSerializer.SerializeToUtf8Bytes(command.Request, JsonOptions);
        var requestHash = Convert.ToHexString(SHA256.HashData(requestBytes));

        // Redis accelerates replay; the stored order receipt remains the durable fallback.
        var cachedReceipt = await _checkoutReceiptCache.ReadAsync(cacheKey, cancellationToken);
        if (cachedReceipt is not null)
        {
            return ValidateReceiptAgainstRequest(cachedReceipt, requestHash);
        }

        var checkoutResult = await CheckoutAsync(command, requestHash, cancellationToken);
        if (checkoutResult.IsSuccess)
        {
            await _checkoutReceiptCache.WriteAsync(cacheKey, checkoutResult.Value!, cancellationToken);
        }

        return checkoutResult;
    }

    private async Task<Result<CheckoutReceipt>> CheckoutAsync(
        CheckoutCommand command,
        string requestHash,
        CancellationToken cancellationToken)
    {
        var customerId = command.Request.CustomerId;
        // Replay must still succeed after checkout has cleared the cart.
        var existingReceipt = await FindReceiptAsync(customerId, command.IdempotencyKey, cancellationToken);
        if (existingReceipt is not null)
        {
            return ValidateReceiptAgainstRequest(existingReceipt, requestHash);
        }

        // Remote cart I/O happens before the transaction and customer lock are opened.
        var cartResult = await _cartServiceClient.GetCartByUserIdAsync(customerId, cancellationToken);
        if (!cartResult.IsSuccess)
        {
            return Result<CheckoutReceipt>.Failure(cartResult.Error!.Value);
        }

        var cart = cartResult.Value;
        if (cart is null || !cart.Items.Any())
        {
            return Result<CheckoutReceipt>.Failure(
                "CART_EMPTY", "Cannot checkout an empty cart", HttpStatusCode.BadRequest);
        }

        return await CheckoutInTransactionAsync(command, cart, requestHash, cancellationToken);
    }

    private async Task<Result<CheckoutReceipt>> CheckoutInTransactionAsync(
        CheckoutCommand command,
        CartResponse cart,
        string requestHash,
        CancellationToken cancellationToken)
    {
        var request = command.Request;
        var customerId = request.CustomerId;
        await using var transaction = await _databaseContext.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, cancellationToken);
        await AcquireCustomerLockAsync(customerId, cancellationToken);

        // Both requests may have fetched the same cart; only the lock holder may create an order.
        // Recheck the receipt because the previous holder may already have committed this key.
        var existingReceipt = await FindReceiptAsync(customerId, command.IdempotencyKey, cancellationToken);
        if (existingReceipt is not null)
        {
            return ValidateReceiptAgainstRequest(existingReceipt, requestHash);
        }

        await EnsureCustomerExistsAsync(customerId, request.ShippingAddress, cancellationToken);
        var order = CreateOrder(request, cart);
        var response = ApiResponseNew<CheckoutResponse>.Ok(
            new CheckoutResponse(order.Id, string.Empty), "Successful");
        var receipt = new CheckoutReceipt(requestHash, (int)HttpStatusCode.OK, JsonSerializer.Serialize(response, JsonOptions));

        // Save the original response on the order so replay does not reconstruct it from live data.
        order.RecordCheckout(command.IdempotencyKey, requestHash, receipt.StatusCode, receipt.Body);
        _databaseContext.Set<OrderEntity>().Add(order);

        // This single SaveChanges persists the order, its receipt, and both staged Outbox messages.
        // The relay forwards messages only after the database transaction commits.
        await StageOrderEventsAsync(order, cancellationToken);
        await _databaseContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result<CheckoutReceipt>.ResponseSuccess(receipt);
    }

    // Read the persisted receipt without tracking or querying the cart again.
    private Task<CheckoutReceipt?> FindReceiptAsync(
        Guid customerId, Guid idempotencyKey, CancellationToken cancellationToken) =>
        _databaseContext.Set<OrderEntity>()
            .AsNoTracking()
            .Where(order => order.CustomerId == customerId && order.IdempotencyKey == idempotencyKey)
            .Select(order => new CheckoutReceipt(
                order.CheckoutRequestHash!, order.CheckoutStatusCode!.Value, order.CheckoutResponseBody!))
            .SingleOrDefaultAsync(cancellationToken);

    private Task AcquireCustomerLockAsync(Guid customerId, CancellationToken cancellationToken) =>
        // Serialize checkouts for this customer; PostgreSQL releases the lock on commit or rollback.
        _databaseContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({customerId.ToString("D")}, 0))", cancellationToken);

    private async Task EnsureCustomerExistsAsync(
        Guid customerId, AddressDto shippingAddress, CancellationToken cancellationToken)
    {
        var customers = _databaseContext.Set<Customer>();
        var exists = await customers.AnyAsync(customer => customer.Id == customerId, cancellationToken);
        if (!exists)
        {
            customers.Add(Customer.Create(customerId, shippingAddress.UserName, shippingAddress.EmailAddress));
        }
    }

    private async Task StageOrderEventsAsync(OrderEntity order, CancellationToken cancellationToken)
    {
        // The saga and Notification receive independent messages through the same scoped EF bus Outbox.
        await _publishEndpoint.Publish<IOrderSubmittedEvent>(new
        {
            OrderId = order.Id,
            UserId = order.CustomerId.ToString(),
            TotalAmount = order.TotalPrice,
            Items = order.OrderItems.Select(item => new OrderSubmittedItem
            {
                ProductId = item.ProductId.ToString(),
                Quantity = item.Quantity,
                UnitPrice = item.Price
            }).ToList()
        }, cancellationToken);

        await OrderNotification.StageAsync(_notificationSendEndpointProvider, order, cancellationToken);
        _logger.LogInformation("Staged checkout events for order {OrderId}", order.Id);
    }

    private static OrderEntity CreateOrder(CheckoutRequest request, CartResponse cart)
    {
        var shippingAddress = request.ShippingAddress;
        var address = Address.Of(shippingAddress.UserName, shippingAddress.EmailAddress,
            shippingAddress.AddressLine, shippingAddress.State, shippingAddress.ZipCode);
        var order = OrderEntity.Create(Guid.NewGuid(), request.CustomerId, request.OrderName, address, address);

        foreach (var item in cart.Items)
        {
            order.Add(item.ProductId, item.Quantity, item.Price);
        }

        return order;
    }

    // Reusing the same key is a replay only when the request body still has the same hash.
    private static Result<CheckoutReceipt> ValidateReceiptAgainstRequest(CheckoutReceipt receipt, string requestHash) =>
        receipt.RequestHash == requestHash
            ? Result<CheckoutReceipt>.ResponseSuccess(receipt)
            : Result<CheckoutReceipt>.Failure(
                "IDEMPOTENCY_CONFLICT",
                "This Idempotency-Key was already used with a different checkout request.",
                HttpStatusCode.Conflict);
}
