using Notification.Application.Commons;
using Notification.Application.Features.Commands.AcceptNotification.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Notification.Application.Abstractions;
using Notification.Contracts;
using Notification.Domain.Entities;
using Notification.Domain.Enums;
using NotificationRecord = Notification.Domain.Entities.Notification;

namespace Notification.Application.Features.Commands.AcceptNotification;

public enum AcceptanceOutcome
{
    Accepted,
    Duplicate,
    Conflict,
    InvalidRequest
}

public sealed record AcceptanceResult(AcceptanceOutcome Outcome, string? Reason = null)
{
    public static readonly AcceptanceResult Accepted = new(AcceptanceOutcome.Accepted);

    public static AcceptanceResult Duplicate(string reason) => new(AcceptanceOutcome.Duplicate, reason);
    public static AcceptanceResult Conflict(string reason) => new(AcceptanceOutcome.Conflict, reason);
    public static AcceptanceResult InvalidRequest(string reason) => new(AcceptanceOutcome.InvalidRequest, reason);
}

public sealed class AcceptNotificationHandler(
    INotificationDbContext databaseContext,
    DeliveryRulePipeline deliveryRulePipeline,
    IDeliveryPublisher deliveryPublisher,
    TimeProvider timeProvider,
    ILogger<AcceptNotificationHandler> logger)
{
    public async Task<AcceptanceResult> HandleAsync(
        NotificationRequested request,
        CancellationToken cancellationToken)
    {
        var acceptedAtUtc = timeProvider.GetUtcNow();
        NotificationTypeDefinition definition;
        (string Parameters, string Hash) payload;
        // Reject malformed input before taking business locks or creating notification rows.
        try
        {
            definition = NotificationRequestValidator.ValidateAndGetDefinition(request, acceptedAtUtc);
            payload = PayloadHasher.Compute(request);
            NotificationRequestValidator.ValidatePayloadSize(payload.Parameters);
        }
        catch (NotificationRequestValidationException exception)
        {
            logger.LogWarning("Rejected notification request {NotificationId}: {Reason}",
                request.NotificationId, exception.Message);
            return AcceptanceResult.InvalidRequest(exception.Message);
        }

        // Join the RabbitMQ consumer Outbox transaction, or own one for direct handler calls.
        await using var ownedTransaction = await databaseContext.BeginAcceptanceAsync(cancellationToken);
        await databaseContext.LockAcceptanceAsync(
            request.NotificationId, request.UserId, request.DeduplicationKey, cancellationToken);

        var existingResult = await FindExistingResultAsync(request, payload.Hash, cancellationToken);
        if (existingResult is not null)
        {
            return existingResult;
        }

        databaseContext.Notifications.Add(
            BuildNotification(request, definition, payload.Parameters, payload.Hash, acceptedAtUtc));

        foreach (var channel in definition.Channels)
        {
            // Evaluate each channel independently, including channels that will be suppressed.
            await AddDeliveryAsync(request, definition, channel, acceptedAtUtc, cancellationToken);
        }

        // Commit notification rows and outgoing commands together through the outbox.
        await databaseContext.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return AcceptanceResult.Accepted;
    }

    private async Task<AcceptanceResult?> FindExistingResultAsync(
        NotificationRequested request, string payloadHash, CancellationToken cancellationToken)
    {
        // Check both identities: a reused notification ID can conflict even when its business key differs.
        var matches = await databaseContext.Notifications
            .AsNoTracking()
            .Where(notification =>
                notification.Id == request.NotificationId ||
                (notification.UserId == request.UserId &&
                 notification.DeduplicationKey == request.DeduplicationKey))
            .ToListAsync(cancellationToken);

        if (matches.Count == 0)
        {
            return null;
        }

        if (matches.Count > 1)
        {
            // The incoming ID and business key refer to different saved notifications.
            return AcceptanceResult.Conflict("notification_id_and_deduplication_key_match_different_rows");
        }

        var existingNotification = matches[0];
        if (existingNotification.UserId != request.UserId ||
            existingNotification.DeduplicationKey != request.DeduplicationKey)
        {
            return AcceptanceResult.Conflict("notification_id_reused_with_different_business_key");
        }

        if (existingNotification.PayloadHash != payloadHash)
        {
            return AcceptanceResult.Conflict("deduplication_key_reused_with_different_payload");
        }

        return AcceptanceResult.Duplicate(existingNotification.Id == request.NotificationId
            ? "duplicate_notification_id"
            : "duplicate_deduplication_key");
    }

    private static NotificationRecord BuildNotification(
        NotificationRequested request,
        NotificationTypeDefinition definition,
        string serializedParameters,
        string payloadHash,
        DateTimeOffset acceptedAtUtc) => new()
    {
        Id = request.NotificationId,
        UserId = request.UserId,
        TypeKey = definition.TypeKey,
        Category = definition.Category,
        Priority = definition.Priority,
        DeduplicationKey = request.DeduplicationKey,
        Parameters = serializedParameters,
        PayloadHash = payloadHash,
        CreatedAt = acceptedAtUtc
    };

    private async Task AddDeliveryAsync(
        NotificationRequested request,
        NotificationTypeDefinition definition,
        Channel channel,
        DateTimeOffset acceptedAtUtc,
        CancellationToken cancellationToken)
    {
        var evaluation = await deliveryRulePipeline.EvaluateAsync(request, definition, channel, cancellationToken);
        // Keep a row for every catalog channel so rejected channels remain auditable.
        var delivery = new NotificationDelivery
        {
            Id = Guid.NewGuid(),
            NotificationId = request.NotificationId,
            Channel = channel,
            Priority = definition.Priority,
            // Keep the address and rendered content stable across retries.
            Recipient = evaluation.Recipient,
            Subject = evaluation.Content?.Subject,
            Body = evaluation.Content?.Body,
            Status = evaluation.SuppressionReason is null ? DeliveryStatus.Queued : DeliveryStatus.Suppressed,
            LastError = evaluation.SuppressionReason,
            CreatedAt = acceptedAtUtc
        };

        databaseContext.Deliveries.Add(delivery);
        if (delivery.Status == DeliveryStatus.Queued)
        {
            // Stage durable work only; provider calls happen later in the delivery consumer.
            await deliveryPublisher.StageAsync(delivery, cancellationToken);
        }
    }
}
