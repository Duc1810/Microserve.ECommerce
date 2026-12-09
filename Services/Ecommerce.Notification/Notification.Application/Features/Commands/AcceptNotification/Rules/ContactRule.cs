using Notification.Application.Commons;
using Notification.Application.Features.Commands.AcceptNotification;
using Notification.Domain.Enums;
using System.Net.Mail;
using System.Text.Json;
using Notification.Application.Abstractions;
using Notification.Contracts;

namespace Notification.Application.Features.Commands.AcceptNotification.Rules;

public sealed class ContactRule(ContactResolver contacts) : IDeliveryRule
{
    public async Task<string?> EvaluateAsync(DeliveryContext context, CancellationToken ct)
    {
        if (context.Definition.TypeKey == NotificationTypeCatalog.RegistrationConfirmation)
        {
            // Auth supplies the pending address only for this Email-only security type.
            var pendingEmail = ExpectedEmail(context);
            if (!MailAddress.TryCreate(pendingEmail, out var address) || address.Address != pendingEmail)
                return "invalid_pending_email";
            context.Recipient = pendingEmail;
            return null;
        }

        var recipient = await contacts.ResolveAsync(context.Request.UserId, context.Channel, ct);
        if (string.IsNullOrWhiteSpace(recipient)) return "no_verified_contact";
        if (context.Definition.TypeKey == NotificationTypeCatalog.PasswordReset &&
            !string.Equals(recipient, ExpectedEmail(context), StringComparison.OrdinalIgnoreCase))
            return "verified_contact_changed";

        context.Recipient = recipient;
        return null;
    }

    private static string? ExpectedEmail(DeliveryContext context) =>
        context.Request.Parameters.TryGetValue("expectedEmail", out var email) &&
        email.ValueKind == JsonValueKind.String ? email.GetString() : null;
}
