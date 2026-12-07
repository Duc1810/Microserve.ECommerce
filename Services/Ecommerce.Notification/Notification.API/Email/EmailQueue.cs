using Microsoft.EntityFrameworkCore;
using Notification.Data;
using System.Security.Cryptography;
using System.Text;

namespace Notification.API.Email;

public sealed class EmailQueue(ApplicationDbContext db)
{
    public static string Key(string channel, string identity) =>
        channel + "-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));

    public async Task<bool> EnqueueAsync(string id, EmailRequestDTO request, CancellationToken ct)
    {
        var payload = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(request);
        var hash = Convert.ToHexString(SHA256.HashData(payload));
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO email_deliveries (id, payload_hash, recipient, subject, body, status, attempts, next_attempt_at)
            VALUES ({id}, {hash}, {request.ToEmail}, {request.Subject}, {request.Body}, 'Pending', 0, timezone('UTC', now()))
            ON CONFLICT (id) DO NOTHING
            """, ct);
        return inserted != 0 || await db.EmailDeliveries.AnyAsync(x => x.Id == id && x.PayloadHash == hash, ct);
    }
}
