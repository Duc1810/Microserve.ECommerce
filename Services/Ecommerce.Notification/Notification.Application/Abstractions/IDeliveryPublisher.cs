using Notification.Domain.Entities;

namespace Notification.Application.Abstractions;

public interface IDeliveryPublisher
{
    Task StageAsync(NotificationDelivery delivery, CancellationToken ct);
}
