using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using Notification.Domain.Entities;
using Notification.Domain.Enums;

namespace Notification.Infrastructure.Persistence.Configurations;

internal sealed class NotificationTemplateConfiguration : IEntityTypeConfiguration<NotificationTemplate>
{
    public void Configure(EntityTypeBuilder<NotificationTemplate> builder)
    {
        builder.ToTable("notification_templates");
        builder.Property(entity => entity.Channel).HasConversion<string>();
        builder.HasIndex(entity => new { entity.TemplateKey, entity.Channel, entity.Language, entity.Version }).IsUnique();
        builder.HasIndex(entity => new { entity.TemplateKey, entity.Channel, entity.Language }).IsUnique().HasFilter("is_active");
    }
}
