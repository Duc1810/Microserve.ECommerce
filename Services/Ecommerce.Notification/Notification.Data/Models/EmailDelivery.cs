namespace Notification.Data;

public sealed class EmailDelivery
{
    public string Id { get; set; } = null!;
    public string PayloadHash { get; set; } = null!;
    public string Recipient { get; set; } = null!;
    public string Subject { get; set; } = null!;
    public string Body { get; set; } = null!;
    public string Status { get; set; } = "Pending";
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public DateTime? SentAt { get; set; }
    public string? LastError { get; set; }
}
