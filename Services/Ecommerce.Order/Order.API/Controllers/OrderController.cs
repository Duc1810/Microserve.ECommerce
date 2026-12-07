using BuildingBlocks.Observability.ApiResponse;
using System.Security.Claims;
using System.Net;
using MediatR;
using Order.Application.Features.Queries.GetOrderPaymentLink;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Order.Application.Dtos;
using Order.Application.Features.Commands.CreateOrder;
using Order.Application.Features.Commands.CheckoutOrder;
using Order.Application.UserCases.GetOrder;


namespace Order.API.Controllers
{
    [ApiController]
    [Route("api/v{version:apiVersion}/[controller]")]
    [ApiVersion("1.0")]
    [Authorize(Policy = "ApiScope")]
    public class OrderController : ControllerBase
    {
        private readonly IMediator _mediator;

        public OrderController(IMediator mediator)
        {
            _mediator = mediator;
        }


        [HttpPost]
        public async Task<IActionResult> CreateOrder([FromBody] OrderDto request)
        {
            var result = await _mediator.Send(new CreateOrderCommand(request));
            return result.ToActionResult();
        }

        [HttpPost("checkout")]
        public async Task<IActionResult> Checkout([FromBody] CheckoutRequest request, [FromHeader(Name = "Idempotency-Key")] string? key, CancellationToken cancellationToken)
        {
            var subject = User.FindFirst("sub")?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(subject, out var customerId) || customerId != request.CustomerId)
                return Forbid();

            if (!Guid.TryParseExact(key, "D", out var idempotencyKey) || idempotencyKey == Guid.Empty)
                return ResultToActionResultExtensions.Fail(HttpStatusCode.BadRequest, "INVALID_IDEMPOTENCY_KEY",
                    "Supply a non-empty UUID in the Idempotency-Key header.");

            var result = await _mediator.Send(new CheckoutCommand(request, idempotencyKey), cancellationToken);
            if (!result.IsSuccess)
                return result.ToActionResult();

            return new ContentResult
            {
                StatusCode = result.Value!.StatusCode,
                ContentType = "application/json; charset=utf-8",
                Content = result.Value.Body
            };
        }

        [HttpGet("{orderId:guid}/payment-link")]
        public async Task<IActionResult> PaymentLink(Guid orderId, CancellationToken cancellationToken)
        {
            var subject = User.FindFirst("sub")?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(subject, out var customerId)) return Forbid();
            var result = await _mediator.Send(new GetOrderPaymentLink(orderId, customerId), cancellationToken);
            return result.ToActionResult();
        }

        [HttpGet]
        [Authorize(Policy = "ApiScope")]
        public async Task<IActionResult> GetOrdersByCustomer(GetOrdersSearchParams request)
        {
            var result = await _mediator.Send(new GetOrdersQuery(request));
            return result.ToActionResult();
        }

    }
}
