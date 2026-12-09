using System.Data.Common;
using System.Data;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Notification.Application.Commons;
using Notification.Contracts;
using Notification.Domain.Enums;
using Notification.Infrastructure.Persistence;
using StackExchange.Redis;

namespace Notification.Infrastructure.Messaging;

internal static class NotificationEndpoints
{
    internal static void Configure(
        IBusRegistrationContext context,
        IRabbitMqBusFactoryConfigurator bus,
        IConfiguration configuration,
        WorkerOptions roles)
    {
        if (roles.Api)
        {
            ConfigureIngressEndpoints(context, bus);
            ConfigureDeliveryEndpoint(context, bus, configuration, Channel.InApp, NotificationPriority.Critical);
        }

        foreach (var channel in roles.Channels)
        {
            ConfigureDeliveryEndpoint(context, bus, configuration, channel, NotificationPriority.Critical);
            ConfigureDeliveryEndpoint(context, bus, configuration, channel, NotificationPriority.Batch);
        }

        bus.ConfigureEndpoints(context);
    }

    internal static void RegisterConsumers(IBusRegistrationConfigurator registration, WorkerOptions roles)
    {
        registration.AddConsumer<SendDeliveryConsumer>().ExcludeFromConfigureEndpoints();
        if (!roles.Api)
        {
            return;
        }

        registration.AddConsumer<NotificationRequestedConsumer>().ExcludeFromConfigureEndpoints();
        registration.AddConsumer<VerifiedContactConsumer>().ExcludeFromConfigureEndpoints();
        registration.AddEntityFrameworkOutbox<NotificationDbContext>(options =>
        {
            options.IsolationLevel = IsolationLevel.ReadCommitted;
            options.UsePostgres();
            options.UseBusOutbox();
        });
    }

    private static void ConfigureIngressEndpoints(IBusRegistrationContext context, IRabbitMqBusFactoryConfigurator bus)
    {
        foreach (var queue in new[] { NotificationQueues.Critical, NotificationQueues.Batch })
        {
            bus.ReceiveEndpoint(queue, endpoint =>
            {
                endpoint.ConfigureConsumeTopology = false;
                // Invalid requests go directly to the error queue. Only DB and Redis failures retry here.
                endpoint.UseMessageRetry(policy =>
                {
                    policy.Handle<DbException>();
                    policy.Handle<DbUpdateException>();
                    policy.Handle<RedisConnectionException>();
                    policy.Handle<RedisTimeoutException>();
                    policy.Intervals(200, 1000, 3000);
                });
                endpoint.UseEntityFrameworkOutbox<NotificationDbContext>(context);
                endpoint.ConfigureConsumer<NotificationRequestedConsumer>(context);
            });
        }

        bus.ReceiveEndpoint(NotificationQueues.Contacts, endpoint =>
        {
            endpoint.UseMessageRetry(policy => policy.Intervals(200, 1000, 3000));
            endpoint.ConfigureConsumer<VerifiedContactConsumer>(context);
        });
    }

    private static void ConfigureDeliveryEndpoint(
        IBusRegistrationContext context,
        IRabbitMqBusFactoryConfigurator bus,
        IConfiguration configuration,
        Channel channel,
        NotificationPriority priority)
    {
        var queue = NotificationQueues.Delivery(channel.ToString(), priority);
        var isBatch = priority == NotificationPriority.Batch;
        var defaultConcurrency = channel == Channel.InApp ? 4 : isBatch ? 2 : 16;
        var defaultPrefetch = channel == Channel.InApp || isBatch ? 4 : 16;

        bus.ReceiveEndpoint(queue, endpoint =>
        {
            endpoint.ConfigureConsumeTopology = false;
            var channelConcurrency = configuration.GetValue($"Delivery:Concurrency:{channel}", defaultConcurrency);
            endpoint.ConcurrentMessageLimit = Math.Clamp(
                configuration.GetValue($"Delivery:Concurrency:{channel}:{priority}", channelConcurrency), 1, 128);
            endpoint.PrefetchCount = Math.Clamp(
                configuration.GetValue($"Delivery:Prefetch:{channel}:{priority}", defaultPrefetch), 1, 256);

            if (isBatch)
            {
                var batchPerSecond = configuration.GetValue($"Delivery:BatchPerSecond:{channel}", 20);
                endpoint.UseRateLimit(batchPerSecond, TimeSpan.FromSeconds(1));
            }

            endpoint.UseMessageRetry(policy => policy.Intervals(NotificationRetryPolicy.IntervalsMs(priority).ToArray()));
            endpoint.ConfigureConsumer<SendDeliveryConsumer>(context);
        });
    }
}
