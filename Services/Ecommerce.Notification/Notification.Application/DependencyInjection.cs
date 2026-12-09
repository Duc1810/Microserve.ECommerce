using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notification.Application.Abstractions;
using Notification.Application.Commons;
using Notification.Application.Commons.Templates;
using Notification.Application.Features.Commands.AcceptNotification;
using Notification.Application.Features.Commands.AcceptNotification.Rules;
using Notification.Application.Features.Commands.ManageAndroidDevice;
using Notification.Application.Features.Commands.MarkRead;
using Notification.Application.Features.Commands.SendDelivery;
using Notification.Application.Features.Commands.UpdateSetting;
using Notification.Application.Features.Queries.GetSettings;
using Notification.Application.Features.Queries.ListInbox;
using Notification.Domain.Enums;

namespace Notification.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<AcceptNotificationHandler>();
        services.AddScoped<SendDeliveryHandler>();
        services.AddScoped<ContactResolver>();
        services.AddScoped<SettingChecker>();
        services.AddScoped<GetSettingsHandler>();
        services.AddScoped<UpdateSettingHandler>();
        services.AddScoped<ListInboxHandler>();
        services.AddScoped<MarkReadHandler>();
        services.AddScoped<AndroidDeviceRegistration>();


        // The pipeline runs these checks in registration order and stops at the first rejection.
        services.AddScoped<IDeliveryRule, SettingRule>();
        services.AddScoped<IDeliveryRule, ContactRule>();
        services.AddScoped<IDeliveryRule, RateLimitRule>();
        services.AddScoped<IDeliveryRule, RenderRule>();
        services.AddScoped<DeliveryRulePipeline>();

        services.AddScoped<TemplateRenderer>();
        services.AddSingleton<IChannelRenderer, EmailRenderer>();
        services.AddSingleton<IChannelRenderer>(new PlainTextRenderer(Channel.InApp));
        services.AddSingleton<IChannelRenderer>(new PlainTextRenderer(Channel.Sms, maximumBodyLength: 480));
        services.AddSingleton<IChannelRenderer>(new PlainTextRenderer(Channel.AndroidPush));
        return services;
    }
}
