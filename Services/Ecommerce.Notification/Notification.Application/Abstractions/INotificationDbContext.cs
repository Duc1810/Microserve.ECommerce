using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Notification.Domain.Entities;
using NotificationRecord = Notification.Domain.Entities.Notification;

namespace Notification.Application.Abstractions;

public interface INotificationDbContext
{
    DbSet<NotificationRecord> Notifications { get; }
    DbSet<NotificationDelivery> Deliveries { get; }
    DbSet<NotificationSetting> Settings { get; }
    DbSet<InboxMessage> Inbox { get; }
    Task<bool> TryRegisterAndroidDeviceAsync(Guid userId, string fid, CancellationToken ct);
    DbSet<UserContact> Contacts { get; }
    DbSet<NotificationTemplate> Templates { get; }
    Task<IDbContextTransaction?> BeginAcceptanceAsync(CancellationToken ct);
    Task LockAcceptanceAsync(Guid id, Guid userId, string deduplicationKey, CancellationToken ct);
    Task<IAsyncDisposable> LockDeliveryAsync(Guid id, CancellationToken ct);
    Task UpsertSettingAsync(NotificationSetting setting, CancellationToken ct);
    Task<int> SaveChangesAsync(CancellationToken ct);
}
