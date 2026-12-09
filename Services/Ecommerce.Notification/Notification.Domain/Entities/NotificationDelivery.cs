using Notification.Domain.Enums;
using Notification.Contracts;

namespace Notification.Domain.Entities;


public sealed class NotificationDelivery
{
    public Guid Id { get; init; }
    public Guid NotificationId { get; init; }
    public Channel Channel { get; init; }
    public NotificationPriority Priority { get; init; }
    public string? Recipient { get; init; }
    public string? Subject { get; init; }
    public string? Body { get; init; }
    public DeliveryStatus Status { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset? LastAttemptAt { get; set; }
    public string? ProviderMessageId { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? SentAt { get; set; }
}
