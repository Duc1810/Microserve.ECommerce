using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Notification.Application.Abstractions;
using Notification.Domain.Entities;
using Notification.Domain.Enums;
using Notification.Infrastructure.Persistence;

namespace Notification.Infrastructure.Senders;

internal sealed class InAppSender(NotificationDbContext databaseContext, IInboxPusher inboxPusher, ILogger<InAppSender> logger)
    : INotificationSender
{
    public Channel Channel => Channel.InApp;

    public async Task<string?> SendAsync(NotificationDelivery delivery, CancellationToken cancellationToken)
    {
        var userId = delivery.Recipient!;
        // The inbox is durable and idempotent; SignalR below is a best-effort update for connected clients.
        await databaseContext.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO inbox_messages (user_id, notification_id, title, body, type, is_read, created_at)
            VALUES ({userId}, {delivery.NotificationId}, {delivery.Subject}, {delivery.Body}, 1, false, now() AT TIME ZONE 'UTC')
            ON CONFLICT (user_id, notification_id) DO NOTHING
            """, cancellationToken);
        var inboxMessage = await databaseContext.Inbox.AsNoTracking().SingleAsync(inboxMessage => inboxMessage.UserId == userId && inboxMessage.NotificationId == delivery.NotificationId, cancellationToken);
        try
        {
            await inboxPusher.PushAsync(inboxMessage, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "SignalR delivery failed for inbox message {InboxMessageId}", inboxMessage.Id);
        }
        return inboxMessage.Id.ToString();
    }
}
