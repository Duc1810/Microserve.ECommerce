using Notification.Domain.Enums;
using Notification.Application.Abstractions;
using Notification.Contracts;
using Notification.Domain.Entities;

namespace Notification.Application.Features.Commands.UpdateSetting;

public sealed class UpdateSettingHandler(INotificationDbContext db)
{
    public Task HandleAsync(Guid userId, Channel channel, bool optIn, CancellationToken ct) =>
        db.UpsertSettingAsync(NotificationSetting.ForMarketing(userId, channel, optIn, DateTimeOffset.UtcNow), ct);
}
