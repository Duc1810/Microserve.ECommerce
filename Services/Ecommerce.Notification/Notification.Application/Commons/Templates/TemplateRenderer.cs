using Notification.Domain.Enums;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Notification.Application.Abstractions;
using Notification.Contracts;

namespace Notification.Application.Commons.Templates;

public sealed partial class TemplateRenderer(INotificationDbContext db, IEnumerable<IChannelRenderer> renderers)
{
    private readonly IReadOnlyDictionary<Channel, IChannelRenderer> byChannel = renderers.ToDictionary(r => r.Channel);

    [GeneratedRegex(@"\{\{([a-zA-Z0-9_]+)\}\}")]
    private static partial Regex Placeholder();

    public async Task<(string Subject, string Body)> RenderAsync(string templateKey, Channel channel,
        IReadOnlyDictionary<string, JsonElement> parameters, CancellationToken ct)
    {
        var strategy = byChannel[channel];
        var language = parameters.TryGetValue("language", out var locale) && locale.ValueKind == JsonValueKind.String
            ? locale.GetString() : "vi";
        if ((templateKey is "password-reset" or "registration-confirmation") &&
            (!parameters.TryGetValue(templateKey == "password-reset" ? "resetUrl" : "confirmUrl", out var resetUrl) || resetUrl.ValueKind != JsonValueKind.String ||
                !Uri.TryCreate(resetUrl.GetString(), UriKind.Absolute, out var link) || link.Scheme is not ("https" or "http")))
            throw new ArgumentException("The account link is invalid.");

        var template = await db.Templates.AsNoTracking().Where(t =>
                t.TemplateKey == templateKey && t.Channel == channel && (t.Language == language || t.Language == "vi") && t.IsActive)
            .OrderByDescending(t => t.Language == language).FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"No active template {templateKey} for {channel}.");

        string Render(string format, bool bodyParameter) => Placeholder().Replace(format, match =>
        {
            if (!parameters.TryGetValue(match.Groups[1].Value, out var value) ||
                value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number))
                throw new ArgumentException($"Missing or invalid template parameter: {match.Groups[1].Value}");
            var text = value.ToString();
            return bodyParameter ? strategy.FormatBodyParameter(text) : text;
        });

        var subject = Render(template.Subject, false);
        if (string.IsNullOrWhiteSpace(subject) || subject.Length > 200 || subject.Any(char.IsControl))
            throw new ArgumentException("Notification subject is invalid.");
        var body = Render(template.Body, true);
        if (body.Contains('\0')) throw new ArgumentException("Notification body contains an invalid character.");
        if (strategy.MaximumBodyLength is int limit && body.Length > limit)
            throw new ArgumentException("Notification body exceeds the channel length limit.");
        return (subject, body);
    }
}
