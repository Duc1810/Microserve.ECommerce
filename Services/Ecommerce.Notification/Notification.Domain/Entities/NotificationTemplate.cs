using Notification.Domain.Enums;
using Notification.Contracts;

namespace Notification.Domain.Entities;

public sealed class NotificationTemplate
{
    public Guid Id { get; init; }
    public required string TemplateKey { get; init; }
    public Channel Channel { get; init; }
    public required string Language { get; init; }
    public int Version { get; init; }
    public required string Subject { get; init; }
    public required string Body { get; init; }
    public bool IsActive { get; init; }
}
