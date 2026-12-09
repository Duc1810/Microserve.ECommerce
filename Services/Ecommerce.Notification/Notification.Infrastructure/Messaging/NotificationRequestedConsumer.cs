using Notification.Application.Features.Commands.AcceptNotification;
using MassTransit;
using Microsoft.Extensions.Logging;
using Notification.Contracts;

namespace Notification.Infrastructure.Messaging;

public sealed class NotificationRequestedConsumer(
    AcceptNotificationHandler handler,
    ILogger<NotificationRequestedConsumer> logger) : IConsumer<NotificationRequested>
{
    public async Task Consume(ConsumeContext<NotificationRequested> context)
    {
        // The handler reports business outcomes; this boundary decides whether the broker may ACK.
        var request = context.Message;
        var result = await handler.HandleAsync(request, context.CancellationToken);
        switch (result.Outcome)
        {
            case AcceptanceOutcome.InvalidRequest:
                // The handler logged the rejection. Fault the message so it reaches the error queue.
                throw new ArgumentException(result.Reason, nameof(context.Message));
            case AcceptanceOutcome.Conflict:
                logger.LogWarning("Notification request {NotificationId} has a deduplication conflict: {Reason}",
                    request.NotificationId, result.Reason);
                throw new NotificationConflictException(result.Reason);
            default:
                // Accepted and duplicate outcomes allow the consumer Outbox transaction to complete.
                logger.LogDebug("Notification request {NotificationId} completed with {Outcome}: {Reason}",
                    request.NotificationId, result.Outcome, result.Reason);
                break;
        }
    }
}

internal sealed class NotificationConflictException(string? reason) : Exception(reason);
