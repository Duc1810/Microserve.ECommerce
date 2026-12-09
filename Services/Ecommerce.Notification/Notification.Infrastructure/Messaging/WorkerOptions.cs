using Notification.Domain.Enums;
using Notification.Contracts;

namespace Notification.Infrastructure.Messaging;

public sealed record WorkerOptions(bool Api, bool Worker, IReadOnlySet<Channel> Channels)
{
    public static WorkerOptions Parse(string? roles, string? channels)
    {
        var selected = (roles ?? "api").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (selected.Count == 0 || selected.Any(r => !r.Equals("api", StringComparison.OrdinalIgnoreCase) &&
            !r.Equals("worker", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Roles must be api, worker, or api,worker.");

        var worker = selected.Contains("worker");
        var result = new HashSet<Channel>();
        if (worker)
        {
            foreach (var name in (channels ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (!Enum.TryParse<Channel>(name, true, out var channel) || channel == Channel.InApp ||
                    !string.Equals(name, channel.ToString(), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Worker:Channels contains invalid outbound channel: {name}");
                result.Add(channel);
            }
            if (result.Count == 0) throw new InvalidOperationException("Worker:Channels is required for role worker.");
        }
        return new WorkerOptions(selected.Contains("api"), worker, result);
    }
}
