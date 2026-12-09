using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using Notification.Domain.Entities;
using Notification.Domain.Enums;

namespace Notification.Infrastructure.Persistence.Configurations;

internal sealed class UserContactConfiguration : IEntityTypeConfiguration<UserContact>
{
    public void Configure(EntityTypeBuilder<UserContact> builder)
    {
        builder.ToTable("user_contacts");
        builder.Property(entity => entity.CreatedAt).HasDefaultValueSql("now()");
        builder.HasIndex(entity => entity.Address).IsUnique().HasFilter("channel = 'AndroidPush'").HasDatabaseName("ux_android_fid");
        builder.Property(entity => entity.Channel).HasConversion<string>();
        builder.HasIndex(entity => new { entity.UserId, entity.Channel, entity.Address }).IsUnique();
        builder.HasIndex(entity => new { entity.UserId, entity.Channel }).IsUnique().HasFilter("is_primary");
    }
}
