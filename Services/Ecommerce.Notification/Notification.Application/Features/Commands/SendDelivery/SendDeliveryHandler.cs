using Notification.Application.Commons;
using Microsoft.EntityFrameworkCore;
using Notification.Application.Abstractions;
using Notification.Domain.Enums;

namespace Notification.Application.Features.Commands.SendDelivery;

public sealed class SendDeliveryHandler(
    INotificationDbContext db,
    ISenderFactory senderFactory,
    SettingChecker settings,
    ContactResolver contacts)
{
    public async Task HandleAsync(Guid deliveryId, CancellationToken cancellationToken)
    {
        // Serialize overlapping commands, then read status after the previous sender releases its lock.
        await using var deliveryLock = await db.LockDeliveryAsync(deliveryId, cancellationToken);
        var delivery = await db.Deliveries.SingleOrDefaultAsync(d => d.Id == deliveryId, cancellationToken);
        if (delivery is null || delivery.Status != DeliveryStatus.Queued)
        {
            return;
        }

        var maxAttempts = NotificationRetryPolicy.MaxAttempts(delivery.Priority);
        if (delivery.Attempts >= maxAttempts)
        {
            // A crashed worker may have saved its final attempt without saving a terminal outcome.
            delivery.Status = DeliveryStatus.Failed;
            delivery.LastError ??= "attempt_budget_exhausted";
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        var owner = await db.Notifications.Where(n => n.Id == delivery.NotificationId)
            .Select(n => new { n.UserId, n.Category }).SingleAsync(cancellationToken);
        // Count processing attempts before external I/O, including late suppression or circuit rejection.
        delivery.Attempts++;
        delivery.LastAttemptAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            // A preference or device registration may have changed since the delivery was queued.
            if (!await settings.AllowedAsync(owner.UserId, owner.Category, delivery.Channel, cancellationToken))
            {
                throw new DeliverySuppressedException("opted_out");
            }

            if (delivery.Channel == Channel.AndroidPush &&
                !await contacts.IsAndroidRegisteredAsync(owner.UserId, delivery.Recipient, cancellationToken))
            {
                throw new DeliverySuppressedException("android_registration_revoked");
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            delivery.ProviderMessageId = await senderFactory.For(delivery.Channel).SendAsync(delivery, timeout.Token);
        }
        catch (DeliverySuppressedException error)
        {
            delivery.Status = DeliveryStatus.Suppressed;
            delivery.LastError = error.Message;
            await db.SaveChangesAsync(cancellationToken);
            return;
        }
        catch (PermanentDeliveryException error)
        {
            // A handled terminal failure returns normally; it does not create a broker error message.
            delivery.Status = DeliveryStatus.Failed;
            delivery.LastError = error.Message;
            await db.SaveChangesAsync(cancellationToken);
            return;
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            delivery.LastError = error.GetType().Name;
            if (delivery.Attempts >= maxAttempts)
            {
                delivery.Status = DeliveryStatus.Failed;
            }

            await db.SaveChangesAsync(cancellationToken);
            if (delivery.Status == DeliveryStatus.Queued)
            {
                // MassTransit retries this command using the same delivery snapshot.
                throw new InvalidOperationException($"Delivery attempt failed: {delivery.LastError}");
            }

            return;
        }

        // A provider may already have accepted the send if this final DB save fails.
        // Provider idempotency or inbox uniqueness is still needed to reduce duplicate effects.
        delivery.Status = DeliveryStatus.Sent;
        delivery.SentAt = DateTimeOffset.UtcNow;
        delivery.LastError = null;
        await db.SaveChangesAsync(cancellationToken);
    }
}
