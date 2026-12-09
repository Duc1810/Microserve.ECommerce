using Microsoft.EntityFrameworkCore;
using Notification.Application.Abstractions;
using Notification.Domain.Entities;

namespace Notification.Application.Features.Queries.ListInbox;

public sealed record InboxPage(IReadOnlyList<InboxMessage> Items, int Total, int UnreadCount);

public sealed class ListInboxHandler(INotificationDbContext db)
{
    public async Task<InboxPage> HandleAsync(string userId, int page, int size, CancellationToken ct)
    {
        var query = db.Inbox.AsNoTracking().Where(m => m.UserId == userId);
        var total = await query.CountAsync(ct);
        var unread = await query.CountAsync(m => !m.IsRead, ct);
        var items = await query.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id)
            .Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new InboxPage(items, total, unread);
    }
}
