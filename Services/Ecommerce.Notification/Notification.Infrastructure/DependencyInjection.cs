using BuildingBlocks.Messaging.MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Notification.Application.Abstractions;
using Notification.Application.Commons;
using Notification.Infrastructure.Messaging;
using Notification.Infrastructure.Persistence;
using Notification.Infrastructure.RateLimiting;
using Notification.Infrastructure.Senders;
using FirebaseMessaging = FirebaseAdmin.Messaging.FirebaseMessaging;

namespace Notification.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services,
        IConfiguration configuration,
        WorkerOptions roles)
    {
        NotificationTypeCatalog.Validate();
        AddPersistence(services, configuration);
        AddSenders(services, configuration, roles);
        services.AddScoped<IDeliveryPublisher, DeliveryPublisher>();
        services.AddSingleton<IRateLimitStore, RedisRateLimitStore>();

        // BuildingBlocks owns the RabbitMQ connection; Notification only defines its endpoints.
        return services.AddMessageBroker(configuration,
            configureExtra: registration => NotificationEndpoints.RegisterConsumers(registration, roles),
            configureBus: (context, bus) => NotificationEndpoints.Configure(context, bus, configuration, roles));
    }

    private static void AddPersistence(IServiceCollection services, IConfiguration configuration)
    {
        // Preserve the timestamp format used by the historical inbox migrations.
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
        services.AddDbContext<NotificationDbContext>(options => options
            .UseNpgsql(configuration.GetConnectionString("DefaultConnection"), postgresOptions =>
                postgresOptions.MigrationsHistoryTable("__NotificationPipelineMigrations"))
            .UseSnakeCaseNamingConvention());
        services.AddScoped<INotificationDbContext>(provider => provider.GetRequiredService<NotificationDbContext>());
    }

    private static void AddSenders(IServiceCollection services, IConfiguration configuration, WorkerOptions roles)
    {
        services.AddScoped<ISenderFactory, SenderFactory>();
        services.AddSingleton<ChannelCircuitBreakers>();

        if (roles.Api)
        {
            services.AddScoped<INotificationSender, InAppSender>();
        }

        services.Configure<EmailSetting>(configuration.GetSection("EmailSetting"));
        services.AddScoped<INotificationSender, EmailSender>();
        services.AddHttpClient(SmsSender.ClientName).ConfigurePrimaryHttpMessageHandler(
            () => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddScoped<INotificationSender, SmsSender>();
        services.AddSingleton(new Lazy<FirebaseMessaging>(() => AndroidPushSender.CreateClient(configuration)));
        services.AddScoped<INotificationSender, AndroidPushSender>();
    }
}
