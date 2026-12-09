using Notification.Application.Commons;
using Notification.Contracts;

namespace Notification.Application.Abstractions;

public interface IRateLimitStore
{
    Task<bool> AllowedAsync(Guid userId, NotificationTypeDefinition type, Guid notificationId, CancellationToken ct);
}
