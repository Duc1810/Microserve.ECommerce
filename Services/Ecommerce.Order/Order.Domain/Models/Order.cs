using Order.Domain.Abtractions;
using Order.Domain.Enums;
using Order.Domain.Events;
using Order.Domain.ValueObjects;


namespace Order.Domain.Models
{
    public class Order : Aggregate<Guid>
    {
        private readonly List<OrderItem> _orderItems = new();
        public IReadOnlyList<OrderItem> OrderItems => _orderItems.AsReadOnly();

        public Guid CustomerId { get; private set; } = default!;
        public Guid? IdempotencyKey { get; private set; }
        public string? CheckoutRequestHash { get; private set; }
        public int? CheckoutStatusCode { get; private set; }
        public string? CheckoutResponseBody { get; private set; }

        public void RecordCheckout(Guid key, string hash, int statusCode, string body)
        {
            IdempotencyKey = key;
            CheckoutRequestHash = hash;
            CheckoutStatusCode = statusCode;
            CheckoutResponseBody = body;
        }

        public string OrderName { get; private set; } = default!;
        public Address ShippingAddress { get; private set; } = default!;
        public Address BillingAddress { get; private set; } = default!;
        public OrderStatus Status { get; private set; } = OrderStatus.Pending;
        public decimal TotalPrice
        {
            get => OrderItems.Sum(x => x.Price * x.Quantity);
            private set { }
        }

        public static Order Create(Guid id, Guid customerId, string orderName, Address shippingAddress, Address billingAddress)
        {
            var order = new Order
            {
                Id = id,
                CustomerId = customerId,
                OrderName = orderName,
                ShippingAddress = shippingAddress,
                BillingAddress = billingAddress,
                Status = OrderStatus.Pending
            };

            order.AddDomainEvent(new OrderCreatedEvent(order));

            return order;
        }

        public void UpdateStatus(OrderStatus status)
        {
            Status = status;
        }

        public void Update(string orderName, Address shippingAddress, Address billingAddress,  OrderStatus status)
        {
            OrderName = orderName;
            ShippingAddress = shippingAddress;
            BillingAddress = billingAddress;
            Status = status;

            AddDomainEvent(new OrderUpdatedEvent(this));
        }

        public void Add(Guid productId, int quantity, decimal price)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(price);

            var orderItem = new OrderItem(Id, productId, quantity, price);
            _orderItems.Add(orderItem);
        }

        public void Remove(Guid productId)
        {
            var orderItem = _orderItems.FirstOrDefault(x => x.ProductId == productId);
            if (orderItem is not null)
            {
                _orderItems.Remove(orderItem);
            }
        }
    }
}
