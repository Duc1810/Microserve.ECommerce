using Notification.Contracts;

namespace Notification.Application.Commons;

public static class NotificationRetryPolicy
{
    private static readonly IReadOnlyList<int> Critical = Array.AsReadOnly(new[] { 2000, 4000, 8000 });
    private static readonly IReadOnlyList<int> Batch = Array.AsReadOnly(new[] { 30000, 120000, 600000 });

    public static IReadOnlyList<int> IntervalsMs(NotificationPriority priority) =>
        priority == NotificationPriority.Critical ? Critical : Batch;

    // One initial processing attempt plus one attempt for each configured retry interval.
    public static int MaxAttempts(NotificationPriority priority) => IntervalsMs(priority).Count + 1;
}
