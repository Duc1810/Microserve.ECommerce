using Notification.Application.Commons.Templates;
using Notification.Application.Features.Commands.AcceptNotification;
using Notification.Domain.Enums;
using Notification.Application.Abstractions;

namespace Notification.Application.Features.Commands.AcceptNotification.Rules;

public sealed class RenderRule(TemplateRenderer renderer) : IDeliveryRule
{
    public async Task<string?> EvaluateAsync(DeliveryContext context, CancellationToken ct)
    {
        context.Content = await renderer.RenderAsync(context.Definition.TemplateKey, context.Channel,
            context.Request.Parameters, ct);
        return null;
    }
}
