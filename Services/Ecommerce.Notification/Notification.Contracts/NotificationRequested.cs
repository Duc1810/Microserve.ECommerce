using System.Text.Json;

namespace Notification.Contracts;


public sealed record NotificationRequested(
    Guid NotificationId,
    string TypeKey,
    Guid UserId,
    string DeduplicationKey,
    string? CorrelationId,
    DateTimeOffset OccurredAtUtc,
    Dictionary<string, JsonElement> Parameters);





public sealed record VerifiedEmailChanged(Guid UserId, string Address, DateTimeOffset VerifiedAt);


public sealed record VerifiedPhoneChanged(Guid UserId, string Address, DateTimeOffset VerifiedAt);
