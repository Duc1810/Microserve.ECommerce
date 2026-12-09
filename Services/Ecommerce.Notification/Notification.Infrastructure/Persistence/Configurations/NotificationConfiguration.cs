using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using Notification.Domain.Entities;
using NotificationRecord = Notification.Domain.Entities.Notification;

namespace Notification.Infrastructure.Persistence.Configurations;

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<NotificationRecord>
{
    public void Configure(EntityTypeBuilder<NotificationRecord> builder)
    {
        builder.ToTable("notifications");
        builder.Property(entity => entity.Id).ValueGeneratedNever();
        builder.Property(entity => entity.Category).HasConversion<string>();
        builder.Property(entity => entity.Priority).HasConversion<string>();
        builder.Property(entity => entity.Parameters).HasColumnType("jsonb");
        builder.HasIndex(entity => new { entity.UserId, entity.DeduplicationKey }).IsUnique();
    }
}
