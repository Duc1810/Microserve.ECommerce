using Notification.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Notification.Application.Abstractions;
using Notification.Contracts;

namespace Notification.Application.Commons;

public sealed class SettingChecker(INotificationDbContext db)
{
    public Task<bool> AllowedAsync(Guid userId, NotificationCategory category, Channel channel, CancellationToken ct) =>
        category != NotificationCategory.Marketing ? Task.FromResult(true) :
            db.Settings.AnyAsync(s => s.UserId == userId && s.Category == category && s.Channel == channel && s.OptIn, ct);
}
