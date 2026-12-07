using Cart.Application.Features.Queries.GetCart;
using Grpc.Core;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Proto = Cart.GrpcContracts;

namespace Cart.API.Services
{
    [Authorize(Policy = "ApiScope")]
    public class CartServiceImpl : Proto.CartService.CartServiceBase
    {
        private readonly IMediator _mediator;

        public CartServiceImpl(IMediator mediator)
        {
            _mediator = mediator;
        }

        public override async Task<Proto.GetCartResponse> GetCart(Proto.GetCartRequest request, ServerCallContext context)
        {
            var result = await _mediator.Send(new GetCartByUserQuery());

            if (!result.IsSuccess || result.Value is null)
            {
                throw new RpcException(new Status(StatusCode.NotFound, result.Error?.Message ?? "Cart not found"));
            }

            var cart = result.Value;
            var response = new Proto.GetCartResponse
            {
                UserName = cart.UserName,
                TotalPrice = (double)cart.TotalPrice
            };

            response.Items.AddRange(cart.Items.Select(i => new Proto.CartItem
            {
                ProductId = i.ProductId.ToString(),
                ProductName = i.ProductName,
                Color = i.Color ?? string.Empty,
                Price = (double)i.Price,
                Quantity = i.Quantity
            }));

            return response;
        }
    }
}
