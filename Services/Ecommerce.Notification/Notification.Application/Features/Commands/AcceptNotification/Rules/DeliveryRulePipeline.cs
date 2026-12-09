using Notification.Application.Commons;
using Notification.Application.Features.Commands.AcceptNotification;
using Notification.Application.Abstractions;
using Notification.Contracts;
using Notification.Domain.Enums;

namespace Notification.Application.Features.Commands.AcceptNotification.Rules;

public sealed record DeliveryRuleResult(
    string? SuppressionReason,
    string? Recipient,
    (string Subject, string Body)? Content);

public sealed class DeliveryRulePipeline(IEnumerable<IDeliveryRule> rules)
{
    public async Task<DeliveryRuleResult> EvaluateAsync(
        NotificationRequested request,
        NotificationTypeDefinition definition,
        Channel channel,
        CancellationToken cancellationToken)
    {
        var context = new DeliveryContext(request, definition, channel);
        // DI order is Setting -> Contact -> RateLimit -> Render.
        // A returned reason stops this channel; an exception aborts acceptance of the whole request.
        foreach (var rule in rules)
        {
            var reason = await rule.EvaluateAsync(context, cancellationToken);
            if (reason is not null)
            {
                return new DeliveryRuleResult(reason, context.Recipient, context.Content);
            }
        }

        return new DeliveryRuleResult(null, context.Recipient, context.Content);
    }
}
