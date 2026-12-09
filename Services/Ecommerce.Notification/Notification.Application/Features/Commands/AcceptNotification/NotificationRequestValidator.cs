using Notification.Application.Commons;
using System.Text;
using Notification.Contracts;

namespace Notification.Application.Features.Commands.AcceptNotification;

internal static class NotificationRequestValidator
{
    private const int MaximumDeduplicationKeyLength = 200;
    private const int MaximumParameterCount = 32;
    private const int MaximumParameterKeyLength = 128;
    private const int MaximumPayloadBytes = 64 * 1024;
    private static readonly TimeSpan MaximumFutureSkew = TimeSpan.FromMinutes(5);

    public static NotificationTypeDefinition ValidateAndGetDefinition(
        NotificationRequested request, DateTimeOffset acceptedAtUtc)
    {
        if (request.NotificationId == Guid.Empty)
        {
            throw new NotificationRequestValidationException("missing_notification_id");
        }

        if (request.UserId == Guid.Empty)
        {
            throw new NotificationRequestValidationException("missing_user_id");
        }

        if (request.OccurredAtUtc == default ||
            request.OccurredAtUtc - acceptedAtUtc > MaximumFutureSkew)
        {
            throw new NotificationRequestValidationException("invalid_occurred_at");
        }

        if (string.IsNullOrWhiteSpace(request.DeduplicationKey) ||
            request.DeduplicationKey.Length > MaximumDeduplicationKeyLength ||
            request.DeduplicationKey.Any(char.IsControl))
        {
            throw new NotificationRequestValidationException("invalid_deduplication_key");
        }

        if (string.IsNullOrWhiteSpace(request.TypeKey) ||
            !NotificationTypeCatalog.TryGet(request.TypeKey, out var definition))
        {
            throw new NotificationRequestValidationException("unknown_notification_type");
        }

        if (request.Parameters is null)
        {
            throw new NotificationRequestValidationException("missing_parameters");
        }

        if (request.Parameters.Count > MaximumParameterCount ||
            request.Parameters.Keys.Any(key => key.Length > MaximumParameterKeyLength))
        {
            throw new NotificationRequestValidationException("parameter_limit_exceeded");
        }

        return definition;
    }

    public static void ValidatePayloadSize(string serializedParameters)
    {
        if (Encoding.UTF8.GetByteCount(serializedParameters) > MaximumPayloadBytes)
        {
            throw new NotificationRequestValidationException("payload_too_large");
        }
    }
}

internal sealed class NotificationRequestValidationException(string reason) : Exception(reason);
