using Notification.Application.Commons;
using Notification.Application.Features.Commands.AcceptNotification;
using Notification.Domain.Enums;
using Notification.Application.Abstractions;

namespace Notification.Application.Features.Commands.AcceptNotification.Rules;

public sealed class SettingRule(SettingChecker settings) : IDeliveryRule
{
    public async Task<string?> EvaluateAsync(DeliveryContext context, CancellationToken ct) =>
        await settings.AllowedAsync(context.Request.UserId, context.Definition.Category, context.Channel, ct)
            ? null : "opted_out";
}
