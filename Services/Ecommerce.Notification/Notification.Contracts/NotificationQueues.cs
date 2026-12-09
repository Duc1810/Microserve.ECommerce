namespace Notification.Contracts;

public enum NotificationPriority { Critical, Batch }

public static class NotificationQueues
{
    public const string Critical = "notification.critical";
    public const string Batch = "notification.batch";
    public const string Contacts = "notification.contacts";

    public static string Ingress(NotificationPriority priority) =>
        priority == NotificationPriority.Critical ? Critical : Batch;

    public static string Delivery(string channel, NotificationPriority priority)
    {
        var suffix = priority == NotificationPriority.Critical ? "critical" : "batch";
        return channel switch
        {
            "InApp" => "send.inapp",
            "Email" => $"send.email.{suffix}",
            "Sms" => $"send.sms.{suffix}",
            "AndroidPush" => $"send.push.{suffix}",
            _ => throw new ArgumentOutOfRangeException(nameof(channel))
        };
    }
}
