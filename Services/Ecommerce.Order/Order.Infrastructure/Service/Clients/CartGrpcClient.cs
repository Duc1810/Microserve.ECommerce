using BuildingBlocks.Results;
using Grpc.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Order.Application.Abstractions;
using Proto = Order.GrpcContracts;

namespace Order.Infrastructure.Service.Clients;

public class CartGrpcClient : ICartServiceClient
{
    private readonly Proto.CartService.CartServiceClient _client;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<CartGrpcClient> _logger;

    private const int TimeoutSeconds = 5;

    public CartGrpcClient(
        Proto.CartService.CartServiceClient client,
        IHttpContextAccessor httpContextAccessor,
        ILogger<CartGrpcClient> logger)
    {
        _client = client;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    public async Task<Result<CartResponse>> GetCartByUserIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Sending gRPC request to Cart Service for UserId: {UserId}", userId);

        try
        {
            var metadata = new Metadata();
            var authorizationHeader = _httpContextAccessor.HttpContext?.Request.Headers["Authorization"].ToString();
            if (!string.IsNullOrEmpty(authorizationHeader))
            {
                metadata.Add("Authorization", authorizationHeader);
            }

            var response = await _client.GetCartAsync(
                new Proto.GetCartRequest(),
                new CallOptions(
                    headers: metadata,
                    deadline: DateTime.UtcNow.AddSeconds(TimeoutSeconds),
                    cancellationToken: cancellationToken));

            var cart = new CartResponse(
                response.UserName,
                response.Items.Select(i => new CartItemDto(
                    Guid.Parse(i.ProductId),
                    i.ProductName,
                    i.Color,
                    (decimal)i.Price,
                    i.Quantity)).ToList(),
                (decimal)response.TotalPrice);

            return Result<CartResponse>.ResponseSuccess(cart);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            _logger.LogWarning(ex, "Cart not found via gRPC for UserId: {UserId}", userId);
            return Result<CartResponse>.Failure("CART_ERROR", ex.Status.Detail, System.Net.HttpStatusCode.NotFound);
        }
        catch (RpcException ex)
        {
            _logger.LogError(ex, "Cart Service gRPC call failed");
            return Result<CartResponse>.Failure(
                "CART_CONNECT_FAILED",
                "Can not connect to Cart Service",
                System.Net.HttpStatusCode.ServiceUnavailable
            );
        }
    }
}
