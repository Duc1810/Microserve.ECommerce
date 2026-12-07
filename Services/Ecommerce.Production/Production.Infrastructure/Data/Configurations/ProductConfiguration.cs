using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Production.Infrastructure.Data.Configurations
{
    internal class ProductConfiguration : IEntityTypeConfiguration<Production.Domain.Entities.Product>
    {
        public void Configure(EntityTypeBuilder<Production.Domain.Entities.Product> builder)
        {

            builder.ToTable("Products");


            builder.HasKey(p => p.Id);
                

            builder.Property(p => p.Name)
                .IsRequired()
                .HasMaxLength(200);

            builder.Property(p => p.Description)
                .HasMaxLength(1000);

            builder.Property(p => p.ImageFile)
                .HasMaxLength(500);

            //builder.Property(p => p.VideoFile)
            //   .HasMaxLength(500);

            builder.Property(p => p.Price)
                .HasColumnType("decimal(18,2)");

            builder.Property(p => p.Slug).HasMaxLength(255);
            // old products have no slug, so uniqueness only applies to rows that have one (column names are snake_case)
            builder.HasIndex(p => p.Slug).IsUnique().HasFilter("slug IS NOT NULL");
            builder.Property(p => p.NameVi).HasMaxLength(255);
            builder.Property(p => p.NameEn).HasMaxLength(255);
            builder.HasOne(p => p.Brand).WithMany(b => b.Products)
                .HasForeignKey(p => p.BrandId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.Property(p => p.Quantity)
                .HasColumnType("integer");



        }
    }
}
