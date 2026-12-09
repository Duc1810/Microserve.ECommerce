using Notification.Domain.Enums;
using Notification.Contracts;

namespace Notification.Domain.Entities;

public sealed class NotificationSetting
{
    private NotificationSetting() { }

    public Guid UserId { get; private init; }
    public NotificationCategory Category { get; private init; }
    public Channel Channel { get; private init; }
    public bool OptIn { get; private init; }
    public DateTimeOffset UpdatedAt { get; private init; }

    public static NotificationSetting ForMarketing(Guid userId, Channel channel, bool optIn, DateTimeOffset updatedAt)
    {
        if (userId == Guid.Empty) throw new ArgumentException("A user ID is required.", nameof(userId));
        if (!Enum.IsDefined(channel)) throw new ArgumentOutOfRangeException(nameof(channel));

        return new NotificationSetting
        {
            UserId = userId, Category = NotificationCategory.Marketing, Channel = channel,
            OptIn = optIn, UpdatedAt = updatedAt.ToUniversalTime()
        };
    }
}
