using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using Notification.Domain.Entities;
using Notification.Domain.Enums;

namespace Notification.Infrastructure.Persistence.Configurations;

internal sealed class NotificationSettingConfiguration : IEntityTypeConfiguration<NotificationSetting>
{
    public void Configure(EntityTypeBuilder<NotificationSetting> builder)
    {
        builder.ToTable("notification_settings", table =>
        {
            table.HasCheckConstraint("ck_notification_settings_marketing", "category = 'Marketing'");
            table.HasCheckConstraint("ck_notification_settings_channel", "channel IN ('InApp', 'Email', 'Sms', 'AndroidPush')");
        });
        builder.HasKey(entity => new { entity.UserId, entity.Category, entity.Channel });
        builder.Property(entity => entity.Category).HasConversion<string>();
        builder.Property(entity => entity.Channel).HasConversion<string>();
        builder.Property(entity => entity.OptIn).HasDefaultValue(false);
        builder.Property(entity => entity.UpdatedAt).HasColumnType("timestamp with time zone");
    }
}
