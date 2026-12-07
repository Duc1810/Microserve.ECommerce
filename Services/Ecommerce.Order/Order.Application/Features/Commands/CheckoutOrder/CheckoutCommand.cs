namespace Order.Application.Features.Commands.CheckoutOrder;

public record CheckoutRequest(Guid CustomerId, AddressDto ShippingAddress, string OrderName);

public record CheckoutCommand(CheckoutRequest Request, Guid IdempotencyKey)
    : ICommand<Result<CheckoutReceipt>>;

public record CheckoutResponse(Guid OrderId, string PaymentUrl);
public record CheckoutReceipt(string RequestHash, int StatusCode, string Body);
