using MassTransit;
using Notification.Application.Abstractions;
using Notification.Contracts;
using Notification.Domain.Entities;

namespace Notification.Infrastructure.Messaging;

internal sealed class DeliveryPublisher(ISendEndpointProvider sendEndpointProvider) : IDeliveryPublisher
{
    public async Task StageAsync(NotificationDelivery delivery, CancellationToken cancellationToken)
    {
        // Resolve through the scoped EF Outbox so the command and delivery commit together.
        var queueName = NotificationQueues.Delivery(delivery.Channel.ToString(), delivery.Priority);
        var sendEndpoint = await sendEndpointProvider.GetSendEndpoint(new Uri($"queue:{queueName}"));
        // Reuse the delivery identity for the outgoing command; handlers also guard the saved status.
        await sendEndpoint.Send(new SendDelivery(delivery.Id), context => context.MessageId = delivery.Id, cancellationToken);
    }
}
