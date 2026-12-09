using Notification.Application.Features.Commands.AcceptNotification;
using Notification.Application.Abstractions;


namespace Notification.Application.Features.Commands.AcceptNotification.Rules;

public sealed class RateLimitRule(IRateLimitStore limiter) : IDeliveryRule
{
    public async Task<string?> EvaluateAsync(DeliveryContext context, CancellationToken ct) =>
        await limiter.AllowedAsync(context.Request.UserId, context.Definition, context.Request.NotificationId, ct)
            ? null : "rate_limited";
}
