using System.Buffers.Binary;
using System.Data;
using MassTransit;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore;
using Notification.Application.Abstractions;
using Notification.Domain.Entities;
using Notification.Domain.Enums;
using NotificationRecord = Notification.Domain.Entities.Notification;

namespace Notification.Infrastructure.Persistence;

public sealed class NotificationDbContext(DbContextOptions<NotificationDbContext> options)
    : DbContext(options), INotificationDbContext
{
    public DbSet<NotificationRecord> Notifications => Set<NotificationRecord>();
    public DbSet<NotificationDelivery> Deliveries => Set<NotificationDelivery>();
    public DbSet<InboxMessage> Inbox => Set<InboxMessage>();
    public DbSet<NotificationSetting> Settings => Set<NotificationSetting>();
    public DbSet<UserContact> Contacts => Set<UserContact>();
    public DbSet<NotificationTemplate> Templates => Set<NotificationTemplate>();

    public async Task<IDbContextTransaction?> BeginAcceptanceAsync(CancellationToken cancellationToken) =>
        Database.CurrentTransaction is null ? await Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken) : null;

    public async Task LockAcceptanceAsync(Guid notificationId, Guid userId, string deduplicationKey, CancellationToken cancellationToken)
    {
        // Serialize the ID and business key separately; unique indexes remain the final DB safeguards.
        var eventKey = $"notification:id:{notificationId:D}";
        var businessKey = $"notification:user:{userId:D}:{deduplicationKey}";
        await Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({eventKey}, 0))", cancellationToken);
        await Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({businessKey}, 1))", cancellationToken);
    }

    public async Task<IAsyncDisposable> LockDeliveryAsync(Guid deliveryId, CancellationToken cancellationToken)
    {
        // A session lock spans provider I/O without keeping a database write transaction open.
        // Keep this physical connection open until the delivery result has been saved.
        var key = BinaryPrimitives.ReadInt64LittleEndian(deliveryId.ToByteArray());
        await Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_lock({key})", cancellationToken);
            return new DeliveryLock(Database, key);
        }
        catch
        {
            await Database.CloseConnectionAsync();
            throw;
        }
    }

    private sealed class DeliveryLock(DatabaseFacade database, long key) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_unlock({key})", CancellationToken.None);
            }
            finally
            {
                await database.CloseConnectionAsync();
            }
        }
    }

    // Auth contact events can arrive out of order. Only replace an older address.
    internal Task UpsertVerifiedContactAsync(
        Guid userId, Channel channel, string address, DateTimeOffset verifiedAt, CancellationToken cancellationToken) =>
        Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO user_contacts (id, user_id, channel, address, verified_at, is_primary)
            VALUES ({Guid.NewGuid()}, {userId}, {channel.ToString()}, {address}, {verifiedAt.ToUniversalTime()}, true)
            ON CONFLICT (user_id, channel) WHERE is_primary DO UPDATE
            SET address = EXCLUDED.address, verified_at = EXCLUDED.verified_at
            WHERE user_contacts.verified_at IS NULL OR user_contacts.verified_at < EXCLUDED.verified_at
            """, cancellationToken);

    public Task UpsertSettingAsync(NotificationSetting setting, CancellationToken cancellationToken) =>
        Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO notification_settings (user_id, category, channel, opt_in, updated_at)
            VALUES ({setting.UserId}, {setting.Category.ToString()}, {setting.Channel.ToString()}, {setting.OptIn}, {setting.UpdatedAt})
            ON CONFLICT (user_id, category, channel) DO UPDATE
            SET opt_in = EXCLUDED.opt_in, updated_at = EXCLUDED.updated_at
            WHERE notification_settings.opt_in IS DISTINCT FROM EXCLUDED.opt_in
            """, cancellationToken);

    public async Task<bool> TryRegisterAndroidDeviceAsync(Guid userId, string installationId, CancellationToken cancellationToken)
    {
        try
        {
            await Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO user_contacts (id, user_id, channel, address, verified_at, is_primary)
                VALUES ({Guid.NewGuid()}, {userId}, 'AndroidPush', {installationId}, now(), true)
                ON CONFLICT (user_id, channel) WHERE is_primary
                DO UPDATE SET address = EXCLUDED.address, verified_at = EXCLUDED.verified_at
                """, cancellationToken);
            return true;
        }
        catch (Npgsql.PostgresException exception) when (exception.SqlState == Npgsql.PostgresErrorCodes.UniqueViolation &&
            exception.ConstraintName == "ux_android_fid")
        {
            return false;
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NotificationDbContext).Assembly,
            type => type.Namespace == "Notification.Infrastructure.Persistence.Configurations");
        modelBuilder.AddInboxStateEntity();
        modelBuilder.AddOutboxMessageEntity();
        modelBuilder.AddOutboxStateEntity();
    }
}
