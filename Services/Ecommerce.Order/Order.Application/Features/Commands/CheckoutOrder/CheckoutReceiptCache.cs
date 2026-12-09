using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;

namespace Order.Application.Features.Commands.CheckoutOrder;

public sealed class CheckoutReceiptCache
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly IDistributedCache _distributedCache;
    private readonly ILogger<CheckoutReceiptCache> _logger;

    public CheckoutReceiptCache(IDistributedCache distributedCache, ILogger<CheckoutReceiptCache> logger)
    {
        _distributedCache = distributedCache;
        _logger = logger;
    }

    // Keep the version and GUID format stable for receipts already cached by existing clients.
    public static string BuildKey(Guid customerId, Guid idempotencyKey) =>
        $"order:checkout:v1:{customerId:N}:{idempotencyKey:N}";

    public async Task<CheckoutReceipt?> ReadAsync(string cacheKey, CancellationToken cancellationToken)
    {
        try
        {
            var serializedReceipt = await _distributedCache.GetStringAsync(cacheKey, cancellationToken);
            if (serializedReceipt is not null &&
                JsonSerializer.Deserialize<CheckoutReceipt>(serializedReceipt, SerializerOptions)
                    is { Body: not null, RequestHash: not null } receipt)
            {
                return receipt;
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Redis failure must not prevent a DB-backed checkout replay; cancellation still propagates.
            _logger.LogWarning(exception, "Checkout cache read failed");
        }

        return null;
    }

    public async Task WriteAsync(string cacheKey, CheckoutReceipt receipt, CancellationToken cancellationToken)
    {
        try
        {
            // Cache expiry does not expire idempotency: the receipt remains on the order row.
            await _distributedCache.SetStringAsync(cacheKey, JsonSerializer.Serialize(receipt, SerializerOptions),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(24) },
                cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The checkout is already committed; a cache write failure cannot undo its success.
            _logger.LogWarning(exception, "Checkout cache write failed");
        }
    }
}
