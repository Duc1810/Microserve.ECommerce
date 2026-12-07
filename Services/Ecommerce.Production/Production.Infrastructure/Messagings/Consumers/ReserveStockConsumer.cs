using BuildingBlocks.Caching.Services;
using BuildingBlocks.Messaging.Events;
using MassTransit;
using Dapper;
using BuildingBlocks.Commands;
using BuildingBlocks.Repository;
using Microsoft.Extensions.Logging;
namespace Production.Application.Features.Consumers.OrderCosumer;

public class ReserveStockConsumer : IConsumer<IReserveStockCommand>
{
    private readonly IUnitOfWork _unitOfRepository;
    private readonly IVersionStore _redisVersionService;
    private readonly ILogger<ReserveStockConsumer> _logger;
    public ReserveStockConsumer(IUnitOfWork unitOfRepository, IVersionStore redisVersionService, ILogger<ReserveStockConsumer> logger)
    {
        _unitOfRepository = unitOfRepository;
        _redisVersionService = redisVersionService;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<IReserveStockCommand> context)
    {
        var createdOrderEvent = context.Message;
        var sortedItems = createdOrderEvent.Items.OrderBy(i => i.ProductId).ToList();

        _logger.LogInformation("Processing stock reservation for Order: {OrderId}", createdOrderEvent.OrderId);
        await _unitOfRepository.BeginTransactionAsync();
        try
        {
            var connection = _unitOfRepository.GetDbConnection();
            var dbTransaction = _unitOfRepository.GetCurrentdTransaction();

            const string updateSql = @"
            UPDATE ""Products""
            SET quantity = quantity - @Qty
            WHERE id = @Id AND (quantity - @Qty >= 0)";

            foreach (var item in sortedItems)
            {
                var affectedRows = await connection.ExecuteAsync(updateSql, new
                {
                    Qty = item.Quantity,
                    Id = Guid.Parse(item.ProductId)
                }, (System.Data.IDbTransaction?)dbTransaction);

                if (affectedRows == 0)
                {
                    _logger.LogWarning("Insufficient stock for Product {ProductId}", item.ProductId);
                    await context.Publish<IStockReservationFailedEvent>(new
                    {
                        OrderId = createdOrderEvent.OrderId,
                        Reason = $"Insufficient stock for Product {item.ProductId}"
                    });
                    return;
                }
            }

            await _unitOfRepository.CommitTransactionAsync();
            _logger.LogInformation("Stock reserved for Order {OrderId}", context.Message.OrderId);

            await context.Publish<IStockReservedEvent>(new
            {
                OrderId = context.Message.OrderId
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reserving stock for Order {OrderId}", context.Message.OrderId);
            await _unitOfRepository.RollbackTransactionAsync();
            await context.Publish<IStockReservationFailedEvent>(new
            {
                OrderId = context.Message.OrderId,
                Reason = "Internal error during stock reservation"
            });
            throw;
        }
    }
}

