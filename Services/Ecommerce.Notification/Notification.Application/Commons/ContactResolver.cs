using Notification.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Notification.Application.Abstractions;
using Notification.Contracts;

namespace Notification.Application.Commons;

public sealed class ContactResolver(INotificationDbContext db)
{
    public Task<string?> ResolveAsync(Guid userId, Channel channel, CancellationToken ct) =>
        channel == Channel.InApp ? Task.FromResult<string?>(userId.ToString("D")) :
            db.Contacts.AsNoTracking()
                .Where(contact => contact.UserId == userId && contact.Channel == channel &&
                    contact.IsPrimary && (channel == Channel.AndroidPush || contact.VerifiedAt != null))
                .Select(contact => contact.Address).SingleOrDefaultAsync(ct);

    public Task<bool> IsAndroidRegisteredAsync(Guid userId, string? fid, CancellationToken ct) =>
        db.Contacts.AnyAsync(c => c.UserId == userId && c.Channel == Channel.AndroidPush &&
            c.IsPrimary && c.Address == fid, ct);
}
