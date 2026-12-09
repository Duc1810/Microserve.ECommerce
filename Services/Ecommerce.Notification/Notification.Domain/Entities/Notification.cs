using Notification.Domain.Enums;
using Notification.Contracts;

namespace Notification.Domain.Entities;

public sealed class Notification
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public required string TypeKey { get; init; }
    public NotificationCategory Category { get; init; }
    public NotificationPriority Priority { get; init; }
    public required string DeduplicationKey { get; init; }
    public required string PayloadHash { get; init; }
    public required string Parameters { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
