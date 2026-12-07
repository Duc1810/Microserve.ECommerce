namespace Order.Application.Commons;

internal static class OrderNotification
{
    public static CreatedEvent From(OrderEntity order)
    {
        return new CreatedEvent
        {
            UserId = order.CustomerId,
            Title = Messages.OrderCreatedTitle,
            Message = Messages.FormatOrderCreatedMessage(order.Id, order.OrderName, order.OrderItems.Count, order.TotalPrice),
            Href = $"https://localhost:7180/Orders/{order.Id}",
            Email = order.ShippingAddress.EmailAddress ?? string.Empty,
            FullName = order.ShippingAddress.UserName,
            OrderId = order.Id,
            Price = order.TotalPrice,
            TotalItem = order.OrderItems.Count,
            Items = order.OrderItems.Select(oi => new CreatedEventItem
            {
                ProductId = oi.ProductId,
                Quantity = oi.Quantity
            }).ToList()
        };
    }
}
