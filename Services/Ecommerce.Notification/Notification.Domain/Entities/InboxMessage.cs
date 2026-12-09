namespace Notification.Domain.Entities;

public sealed class InboxMessage
{
    public int Id { get; init; }
    public required string UserId { get; init; }
    public Guid? NotificationId { get; init; }
    public required string Title { get; init; }
    public required string Body { get; init; }
    public bool IsRead { get; set; }
    public DateTime? ReadAt { get; set; }
    public DateTime? CreatedAt { get; init; }
}
