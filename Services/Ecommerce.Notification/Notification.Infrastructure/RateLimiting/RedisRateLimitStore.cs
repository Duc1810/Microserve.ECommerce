using Microsoft.Extensions.Configuration;
using Notification.Application.Abstractions;
using Notification.Application.Commons;
using Notification.Domain.Enums;

using StackExchange.Redis;

namespace Notification.Infrastructure.RateLimiting;

internal sealed class RedisRateLimitStore(IConfiguration configuration) : IRateLimitStore, IDisposable
{
    private const string Reserve = """
        local now = tonumber(redis.call('TIME')[1])
        local window = tonumber(ARGV[3])
        redis.call('ZREMRANGEBYSCORE', KEYS[1], '-inf', now - window)
        if redis.call('ZSCORE', KEYS[1], ARGV[1]) then return 1 end
        if redis.call('ZCARD', KEYS[1]) >= tonumber(ARGV[2]) then return 0 end
        redis.call('ZADD', KEYS[1], now, ARGV[1])
        redis.call('EXPIRE', KEYS[1], window)
        return 1
        """;

    private readonly Lazy<Task<ConnectionMultiplexer>> _connection = new(() =>
    {
        var options = ConfigurationOptions.Parse(configuration["Delivery:Redis"] ??
            throw new InvalidOperationException("Delivery:Redis is required when rate limiting is enabled."));
        options.AbortOnConnectFail = false;
        return ConnectionMultiplexer.ConnectAsync(options);
    });

    public async Task<bool> AllowedAsync(Guid userId, NotificationTypeDefinition type, Guid notificationId, CancellationToken cancellationToken)
    {
        var defaults = type.Category switch
        {
            NotificationCategory.Security => (Limit: 10, WindowSeconds: 3600),
            NotificationCategory.Transactional => (Limit: 30, WindowSeconds: 3600),
            _ => (Limit: 2, WindowSeconds: 86400)
        };
        var prefix = $"NotificationRateLimit:{type.Category}";
        var limit = configuration.GetValue($"{prefix}:Limit", defaults.Limit);
        if (limit <= 0) return true;
        var window = Math.Max(1, configuration.GetValue($"{prefix}:WindowSeconds", defaults.WindowSeconds));
        var redis = await _connection.Value.WaitAsync(cancellationToken);
        var result = await redis.GetDatabase().ScriptEvaluateAsync(Reserve,
            [(RedisKey)$"notification:quota:v2:{userId:N}:{type.TypeKey}"], [notificationId.ToString("N"), limit, window]).WaitAsync(cancellationToken);
        return (long)result == 1;
    }

    public void Dispose()
    {
        if (_connection.IsValueCreated && _connection.Value.IsCompletedSuccessfully)
            _connection.Value.Result.Dispose();
    }
}
