using Notification.Application.Features.Commands.SendDelivery;
using MassTransit;
using Notification.Contracts;

namespace Notification.Infrastructure.Messaging;

public sealed class SendDeliveryConsumer(SendDeliveryHandler handler) : IConsumer<SendDelivery>
{
    public Task Consume(ConsumeContext<SendDelivery> context) =>
        handler.HandleAsync(context.Message.DeliveryId, context.CancellationToken);
}
