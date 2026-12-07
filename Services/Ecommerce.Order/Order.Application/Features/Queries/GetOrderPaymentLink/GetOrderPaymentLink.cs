using Order.Application.Abstractions;

namespace Order.Application.Features.Queries.GetOrderPaymentLink;

public record GetOrderPaymentLink(Guid OrderId, Guid CustomerId) : IQuery<Result<PaymentLinkResponse>>;
public record PaymentLinkResponse(Guid OrderId, string State, string? PaymentUrl);

public sealed class GetOrderPaymentLinkHandler(IApplicationDbContext db)
    : IQueryHandler<GetOrderPaymentLink, Result<PaymentLinkResponse>>
{
    public async Task<Result<PaymentLinkResponse>> Handle(GetOrderPaymentLink request, CancellationToken ct)
    {
        var result = await (
            from order in db.Orders.AsNoTracking()
            where order.Id == request.OrderId && order.CustomerId == request.CustomerId
            join saga in db.OrderStates on order.Id equals saga.CorrelationId into states
            from state in states.DefaultIfEmpty()
            select new PaymentLinkResponse(order.Id, state == null ? "Pending" : state.CurrentState,
                state != null && state.CurrentState == "StockReservedState" ? state.PaymentUrl : null))
            .SingleOrDefaultAsync(ct);

        return result == null
            ? Result<PaymentLinkResponse>.Failure("ORDER_NOT_FOUND", "Order not found.", HttpStatusCode.NotFound)
            : Result<PaymentLinkResponse>.ResponseSuccess(result);
    }
}
