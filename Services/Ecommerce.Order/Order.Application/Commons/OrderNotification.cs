using System.Text.Json;
using MassTransit;
using Notification.Contracts;

namespace Order.Application.Commons;

internal static class OrderNotification
{
    public static async Task StageAsync(ISendEndpointProvider outbox, OrderEntity order, CancellationToken cancellationToken)
    {
        const string typeKey = "order.created";
        // Stable order-based identifiers let Notification detect redelivery of the same business event.
        var request = new NotificationRequested(order.Id, typeKey, order.CustomerId,
            $"order:{order.Id:D}:created", System.Diagnostics.Activity.Current?.TraceId.ToString(),
            DateTimeOffset.UtcNow, new Dictionary<string, JsonElement>
            {
                ["orderNumber"] = JsonSerializer.SerializeToElement(order.OrderName),
                ["total"] = JsonSerializer.SerializeToElement(order.TotalPrice),
                ["currency"] = JsonSerializer.SerializeToElement("VND")
            });

        // Stage one request, not one message per channel; Notification owns channel selection.
        // The caller saves this send with the order through the scoped EF bus Outbox.
        var endpoint = await outbox.GetSendEndpoint(new Uri($"queue:{NotificationQueues.Critical}"));
        await endpoint.Send(request, cancellationToken);
    }
}
