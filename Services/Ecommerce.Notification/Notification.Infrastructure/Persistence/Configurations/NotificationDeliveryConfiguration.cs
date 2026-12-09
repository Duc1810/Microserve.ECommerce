using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using Notification.Domain.Entities;
using Notification.Domain.Enums;
using NotificationRecord = Notification.Domain.Entities.Notification;

namespace Notification.Infrastructure.Persistence.Configurations;

internal sealed class NotificationDeliveryConfiguration : IEntityTypeConfiguration<NotificationDelivery>
{
    public void Configure(EntityTypeBuilder<NotificationDelivery> builder)
    {
        builder.ToTable("notification_deliveries");
        builder.Property(entity => entity.Id).ValueGeneratedNever();
        builder.Property(entity => entity.Channel).HasConversion<string>();
        builder.Property(entity => entity.Priority).HasConversion<string>();
        builder.Property(entity => entity.Status).HasConversion<string>();
        builder.Property(entity => entity.Attempts).HasDefaultValue(0);
        builder.HasOne<NotificationRecord>().WithMany().HasForeignKey(entity => entity.NotificationId);
        builder.HasIndex(entity => new { entity.NotificationId, entity.Channel }).IsUnique();
    }
}
