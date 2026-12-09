using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Notification.Contracts;

namespace Notification.Application.Features.Commands.AcceptNotification;

public static class PayloadHasher
{
    public static (string Parameters, string Hash) Compute(NotificationRequested request)
    {
        // Sort top-level parameter keys only; nested JSON values keep their original representation.
        var parameters = JsonSerializer.Serialize(
            new SortedDictionary<string, JsonElement>(request.Parameters, StringComparer.Ordinal));
        // Exclude occurrence time and tracing metadata so redelivery can match the same business payload.
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { request.TypeKey, Parameters = parameters }));
        return (parameters, Convert.ToHexString(SHA256.HashData(bytes)));
    }
}
