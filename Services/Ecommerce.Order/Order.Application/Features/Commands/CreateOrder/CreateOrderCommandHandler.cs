
namespace Order.Application.Features.Commands.CreateOrder;


public class CreateOrderCommandHandler : ICommandHandler<CreateOrderCommand, Result<CreateOrderResult>>
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISendEndpointProvider _notificationOutbox;
    private readonly ILogger<CreateOrderCommandHandler> _logger;

    public CreateOrderCommandHandler(IUnitOfWork unitOfWork, ISendEndpointProvider notificationOutbox, ILogger<CreateOrderCommandHandler> logger)
    {
        _unitOfWork = unitOfWork;
        _notificationOutbox = notificationOutbox;
        _logger = logger;
    }

    public async Task<Result<CreateOrderResult>> Handle(CreateOrderCommand request, CancellationToken cancellationToken)
    {
        try
        {

            var payload = request.Order.ShippingAddress;

            var customer = await _unitOfWork.GetRepository<Customer>().GetByPropertyAsync(o => o.Id == request.Order.CustomerId);

            await EnsureCustomerAsync(request.Order.CustomerId, payload.UserName, payload.EmailAddress, cancellationToken, true);

            var order = CreateNewOrder(request.Order);

            await _unitOfWork.GetRepository<OrderEntity>().AddAsync(order);

            // Must happen BEFORE SaveAsync: the EF outbox persists
            // the staged send with the order in SaveChanges.
            await OrderNotification.StageAsync(_notificationOutbox, order, cancellationToken);

            await _unitOfWork.SaveAsync();

            return Result<CreateOrderResult>.ResponseSuccess(new CreateOrderResult(order.Id), Messages.OrderCreatedSuccessfully);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[CreateOrder] unexpected_error customerId={request.Order.CustomerId}", request.Order.CustomerId);
            return Result<CreateOrderResult>.ResponseError(
            code: ErrorCodes.InternalError,
            message: ErrorMessages.InternalServerError,
            status: HttpStatusCode.InternalServerError
            );
        }
    }



    private async Task EnsureCustomerAsync(Guid customerId, string userName, string email, CancellationToken ct, bool save = false)
    {
        var customerRepository = _unitOfWork.GetRepository<Customer>();

        var existing = await customerRepository.GetByPropertyAsync(c => c.Id == customerId);
        if (existing != null)
        {
            return;
        }

        var newCustomer = Customer.Create(
            id: customerId,
            name: userName,
            email: email
        );

        await customerRepository.AddAsync(newCustomer);

        if (save)
        {
            await _unitOfWork.SaveAsync();
        }
    }



    private static OrderEntity CreateNewOrder(OrderDto orderDto)
    {
        var shippingAddress = Address.Of(orderDto.ShippingAddress.UserName, orderDto.ShippingAddress.EmailAddress,
            orderDto.ShippingAddress.AddressLine, orderDto.ShippingAddress.State, orderDto.ShippingAddress.ZipCode);
        var billingAddress = Address.Of(orderDto.ShippingAddress.UserName, orderDto.ShippingAddress.EmailAddress,
            orderDto.ShippingAddress.AddressLine, orderDto.ShippingAddress.State, orderDto.ShippingAddress.ZipCode);

        var newOrder = OrderEntity.Create(
                id: Guid.NewGuid(),
                customerId: orderDto.CustomerId,
                orderName: orderDto.OrderName,
                shippingAddress: shippingAddress,
                billingAddress: billingAddress

                );

        foreach (var orderItemDto in orderDto.OrderItems)
        {
            newOrder.Add(orderItemDto.ProductId, orderItemDto.Quantity, orderItemDto.Price);
        }
        return newOrder;
    }
}
