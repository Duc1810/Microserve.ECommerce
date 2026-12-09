using Notification.Domain.Enums;
using Notification.Contracts;

namespace Notification.Domain.Entities;

public sealed class UserContact
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public Channel Channel { get; init; }
    public required string Address { get; init; }
    public DateTimeOffset? VerifiedAt { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public bool IsPrimary { get; init; }
}
