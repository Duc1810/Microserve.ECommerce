using Microsoft.EntityFrameworkCore;
using Notification.Application.Abstractions;

namespace Notification.Application.Features.Commands.MarkRead;

public sealed class MarkReadHandler(INotificationDbContext db)
{
    public async Task<bool> HandleAsync(string userId, int? messageId, CancellationToken ct)
    {
        var items = db.Inbox.Where(m => m.UserId == userId);
        if (messageId.HasValue) items = items.Where(m => m.Id == messageId.Value);
        var utc = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);
        var changed = await items.Where(m => !m.IsRead)
            .ExecuteUpdateAsync(update => update.SetProperty(m => m.IsRead, true).SetProperty(m => m.ReadAt, utc), ct);
        return !messageId.HasValue || changed != 0 || await items.AnyAsync(ct);
    }
}
