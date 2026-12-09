using Notification.Domain.Entities;

namespace Notification.Application.Abstractions;

public interface IInboxPusher
{
    Task PushAsync(InboxMessage message, CancellationToken ct);
}
