using BuildingBlocks.Messaging.Events;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Notification.Data;
using System.Globalization;
using System.Text;

namespace Notification.BLL.Features.Event;

public class NotificationCreatedEventConsumer(ApplicationDbContext db, INotificationDispatcher dispatcher)
    : IConsumer<CreatedEvent>
{
    public async Task Consume(ConsumeContext<CreatedEvent> context)
    {
        var message = context.Message;
        var userId = message.UserId.ToString();
        var titleUnsign = RemoveDiacritics(message.Title);
        var ct = context.CancellationToken;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Notifications"
                (source_order_id, user_id, title, title_unsign, message, href, type, is_read, created_at)
            VALUES ({message.OrderId}, {userId}, {message.Title}, {titleUnsign}, {message.Message},
                    {message.Href}, {(int)NotificationType.USER}, false, timezone('UTC', now()))
            ON CONFLICT (source_order_id) DO NOTHING
            """, ct);
        // Commit the inbox row first so a client can fetch it as soon as SignalR wakes it.
        // A broker retry can resume a failed push using the same notification ID.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var notifications = await db.Carts.FromSqlInterpolated($"""
            SELECT * FROM "Notifications" WHERE source_order_id = {message.OrderId} FOR UPDATE
            """).ToListAsync(ct);
        var notification = notifications.Single();
        if (notification.PushedAt is null)
        {
            await dispatcher.PushToUserAsync(userId, notification.Adapt<NotificationDto>(), ct);
            notification.PushedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }
    private static string? RemoveDiacritics(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return input;
        } 

        var normalized = input.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(capacity: normalized.Length);

        foreach (var ch in normalized)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(ch);
            }
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
