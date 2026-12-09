using Notification.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Notification.Application.Abstractions;
using Notification.Contracts;

namespace Notification.Application.Features.Queries.GetSettings;

public sealed record NotificationPreference(NotificationCategory Category, Channel Channel, bool OptIn, DateTimeOffset? UpdatedAt);

public sealed class GetSettingsHandler(INotificationDbContext db)
{
    public async Task<IReadOnlyList<NotificationPreference>> HandleAsync(Guid userId, CancellationToken ct)
    {
        var settings = await db.Settings.AsNoTracking()
            .Where(s => s.UserId == userId && s.Category == NotificationCategory.Marketing)
            .ToDictionaryAsync(s => s.Channel, ct);

        return Enum.GetValues<Channel>().Select(channel =>
        {
            var setting = settings.GetValueOrDefault(channel);
            return new NotificationPreference(NotificationCategory.Marketing, channel,
                setting?.OptIn ?? false, setting?.UpdatedAt);
        }).ToArray();
    }

}
