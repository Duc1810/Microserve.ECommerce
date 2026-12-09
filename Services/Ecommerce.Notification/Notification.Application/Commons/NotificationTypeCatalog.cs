using System.Diagnostics.CodeAnalysis;
using Notification.Contracts;
using Notification.Domain.Enums;

namespace Notification.Application.Commons;

public sealed record NotificationTypeDefinition(string TypeKey, NotificationCategory Category,
    NotificationPriority Priority, IReadOnlyList<Channel> Channels, string TemplateKey)
{
    public string QueueName => NotificationQueues.Ingress(Priority);
}

public static class NotificationTypeCatalog
{
    public const string OrderCreated = "order.created";
    public const string RegistrationConfirmation = "auth.registration-confirmation";
    public const string PasswordReset = "auth.password-reset";
    public const string PromoCode = "marketing.promo-code";
    public const string Campaign = "marketing.campaign";
    // Standalone SMS promotions use their own type and template.
    public const string SmsPromo = "marketing.sms-promo";

    private static readonly IReadOnlyDictionary<string, NotificationTypeDefinition> Items =
        new Dictionary<string, NotificationTypeDefinition>(StringComparer.Ordinal)
        {
            // One order request creates one delivery row per channel, including suppressed channels.
            [OrderCreated] = new(OrderCreated, NotificationCategory.Transactional, NotificationPriority.Critical,
                Array.AsReadOnly(new[] { Channel.InApp, Channel.Email, Channel.Sms, Channel.AndroidPush }),
                "order-confirmation"),
            [RegistrationConfirmation] = new(RegistrationConfirmation, NotificationCategory.Security,
                NotificationPriority.Critical, Array.AsReadOnly(new[] { Channel.Email }), "registration-confirmation"),
            [PasswordReset] = new(PasswordReset, NotificationCategory.Security, NotificationPriority.Critical,
                Array.AsReadOnly(new[] { Channel.Email }), "password-reset"),
            [PromoCode] = new(PromoCode, NotificationCategory.Marketing, NotificationPriority.Batch,
                Array.AsReadOnly(new[] { Channel.Email, Channel.AndroidPush }), "promo-code"),
            [Campaign] = new(Campaign, NotificationCategory.Marketing, NotificationPriority.Batch,
                Array.AsReadOnly(new[] { Channel.Email, Channel.AndroidPush, Channel.InApp }), "campaign"),
            [SmsPromo] = new(SmsPromo, NotificationCategory.Marketing, NotificationPriority.Batch,
                Array.AsReadOnly(new[] { Channel.Sms }), "sms-promo")
        };

    public static void Validate()
    {
        foreach (var item in Items.Values)
        {
            if (item.Category == NotificationCategory.Marketing && item.Priority != NotificationPriority.Batch ||
                item.Category == NotificationCategory.Security &&
                    (item.Priority != NotificationPriority.Critical || item.Channels.Contains(Channel.InApp)))
                throw new InvalidOperationException($"Invalid notification policy for {item.TypeKey}.");
        }
    }

    internal static bool TryGet(string typeKey, [NotNullWhen(true)] out NotificationTypeDefinition? definition) =>
        Items.TryGetValue(typeKey, out definition);

    public static NotificationTypeDefinition GetRequired(string typeKey) =>
        TryGet(typeKey, out var definition) ? definition :
            throw new ArgumentException($"Unknown notification type: {typeKey}", nameof(typeKey));
}
