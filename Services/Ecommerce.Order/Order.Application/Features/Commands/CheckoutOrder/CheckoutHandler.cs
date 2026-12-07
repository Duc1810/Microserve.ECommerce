using BuildingBlocks.Commands;
using Microsoft.Extensions.Caching.Distributed;
using Order.Application.Abstractions;
using System.Security.Cryptography;
using System.Text.Json;

namespace Order.Application.Features.Commands.CheckoutOrder
{
    public class CheckoutHandler(
        ICartServiceClient cartServiceClient,
        IUnitOfWork unitOfWork,
        IPublishEndpoint publishEndpoint,
        DbContext db,
        IDistributedCache cache,
        ILogger<CheckoutHandler> logger) : ICommandHandler<CheckoutCommand, Result<CheckoutReceipt>>
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        public async Task<Result<CheckoutReceipt>> Handle(CheckoutCommand command, CancellationToken cancellationToken)
        {
            var request = command.Request;
            var key = command.IdempotencyKey;
            var cacheKey = $"order:checkout:v1:{request.CustomerId:N}:{key:N}";
            var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request, Json)));

            try
            {
                var cached = await cache.GetStringAsync(cacheKey, cancellationToken);
                if (cached != null && JsonSerializer.Deserialize<CheckoutReceipt>(cached, Json) is { Body: not null, RequestHash: not null } receipt)
                    return Replay(receipt, hash);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Checkout cache read failed");
            }

            CheckoutReceipt saved;
            await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
            {
                // Serialize checkouts for a customer, including creation of their first customer row.
                // PostgreSQL releases this lock when the order/outbox transaction ends.
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock(hashtextextended({request.CustomerId.ToString("D")}, 0))", cancellationToken);
                var existing = await db.Set<OrderEntity>().AsNoTracking()
                    .Where(o => o.CustomerId == request.CustomerId && o.IdempotencyKey == key)
                    .Select(o => new CheckoutReceipt(o.CheckoutRequestHash!, o.CheckoutStatusCode!.Value, o.CheckoutResponseBody!))
                    .SingleOrDefaultAsync(cancellationToken);
                if (existing != null)
                {
                    saved = existing;
                }
                else
                {
                    var cartResult = await cartServiceClient.GetCartByUserIdAsync(request.CustomerId, cancellationToken);
                    if (!cartResult.IsSuccess)
                        return Result<CheckoutReceipt>.Failure(cartResult.Error!.Value);

                    var cart = cartResult.Value;
                    if (cart == null || !cart.Items.Any())
                        return Result<CheckoutReceipt>.Failure("CART_EMPTY", "Cannot checkout an empty cart", HttpStatusCode.BadRequest);

                    await EnsureCustomerSync(request.CustomerId, request.ShippingAddress);
                    var order = CreateOrderEntity(request, cart);
                    var body = ApiResponseNew<CheckoutResponse>.Ok(new CheckoutResponse(order.Id, string.Empty), "Successful");
                    saved = new CheckoutReceipt(hash, (int)HttpStatusCode.OK, JsonSerializer.Serialize(body, Json));
                    order.RecordCheckout(key, hash, saved.StatusCode, saved.Body);
                    await unitOfWork.GetRepository<OrderEntity>().AddAsync(order);
                    await PublishCheckoutEvent(order, cancellationToken);
                    await publishEndpoint.Publish(OrderNotification.From(order), cancellationToken);
                    await db.SaveChangesAsync(cancellationToken);
                }
                await transaction.CommitAsync(cancellationToken);
            }

            try
            {
                await cache.SetStringAsync(cacheKey, JsonSerializer.Serialize(saved, Json),
                    new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(24) }, cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Checkout cache write failed");
            }
            return Replay(saved, hash);
        }

        private static Result<CheckoutReceipt> Replay(CheckoutReceipt saved, string hash)
            => saved.RequestHash == hash
                ? Result<CheckoutReceipt>.ResponseSuccess(saved)
                : Result<CheckoutReceipt>.Failure("IDEMPOTENCY_CONFLICT",
                    "This Idempotency-Key was already used with a different checkout request.", HttpStatusCode.Conflict);

        private OrderEntity CreateOrderEntity(CheckoutRequest request, CartResponse cart)
        {
            var address = Address.Of(request.ShippingAddress.UserName, request.ShippingAddress.EmailAddress,
                                    request.ShippingAddress.AddressLine, request.ShippingAddress.State, request.ShippingAddress.ZipCode);

            var order = OrderEntity.Create(Guid.NewGuid(), request.CustomerId, request.OrderName, address, address);

            foreach (var item in cart.Items)
            {
                order.Add(item.ProductId, item.Quantity, item.Price);
            }
            return order;
        }

        private async Task EnsureCustomerSync(Guid customerId, AddressDto address)
        {
            var genericRepository = unitOfWork.GetRepository<Customer>();
            var existing = await genericRepository.GetByPropertyAsync(c => c.Id == customerId);
            if (existing == null)
            {
                var newCustomer = Customer.Create(customerId, address.UserName, address.EmailAddress);
                await genericRepository.AddAsync(newCustomer);
            }
        }
        private async Task PublishCheckoutEvent(
            OrderEntity order,
            CancellationToken cancellationToken)
        {
            logger.LogInformation("[Checkout] Publishing OrderSubmittedEvent for OrderId: {OrderId}", order.Id);

            await publishEndpoint.Publish<IOrderSubmittedEvent>(new
            {
                OrderId = order.Id,
                UserId = order.CustomerId.ToString(),
                TotalAmount = order.TotalPrice,

                Items = order.OrderItems.Select(item => new BuildingBlocks.Commands.OrderItemDto
                {
                    ProductId = item.ProductId.ToString(),
                    Quantity = item.Quantity,
                    UnitPrice = item.Price
                }).ToList()

            }, cancellationToken);

            logger.LogInformation("[Saga] Order Submitted Event published successfully for OrderId: {OrderId}", order.Id);
        }
    }
}
