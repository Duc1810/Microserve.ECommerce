using BuildingBlocks.Commands;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using PaymentService.Data;

namespace PaymentService.Consumers;

public sealed class ProcessPaymentConsumer(PaymentDbContext db) : IConsumer<IProcessPaymentCommand>
{
    public async Task Consume(ConsumeContext<IProcessPaymentCommand> context)
    {
        var command = context.Message;
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO payment_attempts (order_id, amount, message_id)
            SELECT {command.OrderId}, {command.Amount}, {Guid.NewGuid()}
            WHERE NOT EXISTS (SELECT 1 FROM transactions WHERE order_id = {command.OrderId} AND status = 1)
            ON CONFLICT (order_id) DO NOTHING
            """, context.CancellationToken);
        if (inserted == 0 && await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT 1 FROM payment_attempts WHERE order_id = {command.OrderId}
                AND amount <> {command.Amount}) AS "Value"
            """).SingleAsync(context.CancellationToken))
            throw new InvalidOperationException($"Conflicting payment amount for order {command.OrderId}");
    }
}
