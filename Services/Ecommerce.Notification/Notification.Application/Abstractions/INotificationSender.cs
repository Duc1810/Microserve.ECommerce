using Notification.Domain.Enums;
using Notification.Contracts;
using Notification.Domain.Entities;

namespace Notification.Application.Abstractions;

public interface INotificationSender
{
    Channel Channel { get; }
    Task<string?> SendAsync(NotificationDelivery delivery, CancellationToken ct);
}

public interface ISenderFactory
{
    INotificationSender For(Channel channel);
}
