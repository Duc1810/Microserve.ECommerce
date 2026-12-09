using Notification.Application.Features.Commands.AcceptNotification;

namespace Notification.Application.Abstractions;

public interface IDeliveryRule
{
    Task<string?> EvaluateAsync(DeliveryContext context, CancellationToken ct);
}
