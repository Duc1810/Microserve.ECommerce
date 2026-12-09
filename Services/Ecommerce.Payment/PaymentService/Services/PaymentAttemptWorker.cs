using System.ComponentModel.DataAnnotations.Schema;
using BuildingBlocks.Commands;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using PaymentService.Data;
using PaymentService.Service;
using Microsoft.Extensions.Options;

namespace PaymentService.Services;

public sealed class PaymentAttemptWorker(IServiceScopeFactory scopes, IOptions<PayOSConfig> config, ILogger<PaymentAttemptWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                if (await ProcessNextAsync(scope.ServiceProvider, stoppingToken))
                    continue;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Payment attempt worker could not finish its iteration");
            }
            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
    }

    private async Task<bool> ProcessNextAsync(IServiceProvider services, CancellationToken token)
    {
        var db = services.GetRequiredService<PaymentDbContext>();
        var lease = Guid.NewGuid();
        // Persist uncertainty before sending the request. A replacement worker always looks up
        // the same code after a crash or an expired lease.
        var claims = await db.Database.SqlQuery<PaymentClaim>($"""
            WITH candidate AS (
                SELECT order_id, state FROM payment_attempts
                WHERE NOT published AND available_at <= now()
                ORDER BY available_at, order_id LIMIT 1 FOR UPDATE SKIP LOCKED
            )
            UPDATE payment_attempts a SET updated_at = now(), lease_id = {lease},
                available_at = now() + interval '2 minutes',
                state = CASE WHEN a.state = 'pending' THEN 'unknown' ELSE a.state END
            FROM candidate c WHERE a.order_id = c.order_id
            RETURNING a.order_id AS "OrderId", a.order_code AS "OrderCode", a.amount AS "Amount",
                c.state AS "State", a.checkout_url AS "CheckoutUrl", a.failure_reason AS "FailureReason",
                a.message_id AS "MessageId"
            """).ToListAsync(token);
        if (claims.Count == 0) return false;
        var claim = claims[0];
        if (claim.State is "created" or "failed")
        {
            var bus = services.GetRequiredService<IPublishEndpoint>();
            if (claim.State == "created")
                await bus.Publish<IPaymentLinkCreatedEvent>(new { claim.OrderId, PaymentUrl = claim.CheckoutUrl, claim.OrderCode },
                    ctx => ctx.MessageId = claim.MessageId, token);
            else
                await bus.Publish<IPaymentFailedEvent>(new { claim.OrderId, Reason = claim.FailureReason },
                    ctx => ctx.MessageId = claim.MessageId, token);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE payment_attempts SET updated_at = now(), published = true, lease_id = NULL
                WHERE order_id = {claim.OrderId} AND lease_id = {lease}
                """, token);
            return true;
        }

        string? url = null;
        string? reason = null;
        if (claim.Amount <= 0 || claim.Amount > int.MaxValue || claim.Amount != decimal.Truncate(claim.Amount))
            reason = "Payment requires a positive whole VND amount in the supported range";
        else
        {
            var provider = services.GetRequiredService<IPayOSService>();
            try
            {
                if (claim.State == "unknown")
                {
                    url = await provider.FindPaymentLinkAsync(claim.OrderCode, claim.Amount, token);
                    if (url == null)
                    {
                        logger.LogWarning("Payment requires reconciliation for order {OrderId}, code {OrderCode}", claim.OrderId, claim.OrderCode);
                        return true;
                    }
                }
                else
                {
                    url = await provider.CreatePaymentLinkAsync(claim.OrderCode, claim.Amount, "THANHTOAN",
                        config.Value.ReturnUrl, config.Value.CancelUrl, token);
                }
            }
            catch (PaymentLinkUnavailableException ex)
            {
                reason = ex.Message;
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Payment outcome unknown for order {OrderId}, code {OrderCode}", claim.OrderId, claim.OrderCode);
                return true; // The lease expiry schedules reconciliation.
            }
        }

        // The result doubles as the transactional outbox record until publish is confirmed.
        var state = reason == null ? "created" : "failed";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE payment_attempts SET updated_at = now(), state = {state}, checkout_url = {url}, failure_reason = {reason},
                available_at = now(), lease_id = NULL
            WHERE order_id = {claim.OrderId} AND lease_id = {lease}
            """, token);
        return true;
    }

    private sealed class PaymentClaim
    {
        [Column("OrderId")]
        public Guid OrderId { get; set; }
        [Column("OrderCode")]
        public long OrderCode { get; set; }
        [Column("Amount")]
        public decimal Amount { get; set; }
        [Column("State")]
        public string State { get; set; } = "";
        [Column("CheckoutUrl")]
        public string? CheckoutUrl { get; set; }
        [Column("FailureReason")]
        public string? FailureReason { get; set; }
        [Column("MessageId")]
        public Guid MessageId { get; set; }
    }
}
