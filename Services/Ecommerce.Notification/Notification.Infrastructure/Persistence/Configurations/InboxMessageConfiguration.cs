using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using Notification.Domain.Entities;

namespace Notification.Infrastructure.Persistence.Configurations;

internal sealed class InboxMessageConfiguration : IEntityTypeConfiguration<InboxMessage>
{
    public void Configure(EntityTypeBuilder<InboxMessage> builder)
    {
        builder.ToTable("inbox_messages", table => table.ExcludeFromMigrations());
        builder.Property(entity => entity.UserId).HasMaxLength(64);
        builder.Property(entity => entity.Title).HasMaxLength(200);
        builder.Property(entity => entity.CreatedAt).HasColumnType("timestamp without time zone");
        builder.Property(entity => entity.ReadAt).HasColumnType("timestamp without time zone");
        builder.HasIndex(entity => new { entity.UserId, entity.NotificationId }).IsUnique();
    }
}
