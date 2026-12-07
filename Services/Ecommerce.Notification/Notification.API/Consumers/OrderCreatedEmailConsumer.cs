using BuildingBlocks.Messaging.Events;
using MassTransit;
using Notification.API.Email;
using System.Net;

namespace Notification.API.Consumers;

public class OrderCreatedEmailConsumer(EmailQueue queue) : IConsumer<CreatedEvent>
{
    public Task Consume(ConsumeContext<CreatedEvent> context)
    {
        var order = context.Message;
        return queue.EnqueueAsync(EmailQueue.Key("order", order.OrderId.ToString()), new EmailRequestDTO
        {
            ToEmail = order.Email,
            Subject = "✅ Xác nhận đơn hàng",
            Body = $"""
                <h2>Đặt hàng thành công</h2>
                <p>Xin chào {WebUtility.HtmlEncode(order.FullName)},</p>
                <p>Bạn đã tạo đơn hàng <b>{order.OrderId}</b></p>
                <ul><li>Số sản phẩm: {order.TotalItem}</li><li>Tổng tiền: {order.Price:N0}</li></ul>
                """
        }, context.CancellationToken);
    }
}
