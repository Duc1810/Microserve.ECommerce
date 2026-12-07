using Microsoft.EntityFrameworkCore;

using Notification.Data;

namespace Notification.API.Email;

public sealed class EmailDeliveryWorker(
    IServiceScopeFactory scopes,
    IEmailTransport transport,
    ILogger<EmailDeliveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await DeliverNextAsync(stoppingToken))
                    continue;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Could not process the email delivery queue");
            }
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }

    private async Task<bool> DeliverNextAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var due = await db.EmailDeliveries.FromSqlRaw("""
            SELECT * FROM email_deliveries
            WHERE status = 'Pending' AND next_attempt_at <= timezone('UTC', now())
            ORDER BY next_attempt_at, id LIMIT 1 FOR UPDATE SKIP LOCKED
            """).ToListAsync(ct);
        if (due.Count == 0)
            return false;

        var row = due[0];
        row.Attempts++;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(45));
            await transport.SendAsync(row, deadline.Token);
            row.Status = "Sent";
            row.SentAt = DateTime.UtcNow;
            row.LastError = null;
            row.Body = string.Empty;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            row.LastError = ex.GetType().Name;
            row.NextAttemptAt = DateTime.UtcNow.AddSeconds(15 * Math.Pow(2, row.Attempts - 1));
            if (row.Attempts >= 8)
                row.Status = "Failed";
            logger.LogWarning("Email {DeliveryId} attempt {Attempt} ended with {Error}, status {Status}",
                row.Id, row.Attempts, row.LastError, row.Status);
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
