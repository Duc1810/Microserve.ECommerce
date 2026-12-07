using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Production.Domain.Entities.Catalog;

namespace Production.Infrastructure.Data.Configurations.Catalog;

internal class BrandConfiguration : IEntityTypeConfiguration<Brand>
{
    public void Configure(EntityTypeBuilder<Brand> b)
    {
        b.ToTable("Brands");
        b.Property(x => x.Slug).HasMaxLength(255).IsRequired();
        b.HasIndex(x => x.Slug).IsUnique();
        b.Property(x => x.NameVi).HasMaxLength(255).IsRequired();
        b.Property(x => x.NameEn).HasMaxLength(255);
        b.Property(x => x.Region).HasMaxLength(100);
    }
}

internal class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> b)
    {
        b.ToTable("Categories");
        // ids come from the source shop (category_id), so the importer sets them
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Slug).HasMaxLength(255).IsRequired();
        b.HasIndex(x => x.Slug).IsUnique();
        b.Property(x => x.NameVi).HasMaxLength(255).IsRequired();
        b.Property(x => x.NameEn).HasMaxLength(255);
        b.HasOne(x => x.Parent).WithMany(x => x.Children)
            .HasForeignKey(x => x.ParentId)
            .OnDelete(DeleteBehavior.Restrict); // deleting a parent must not silently delete its children
    }
}

internal class ProductCategoryConfiguration : IEntityTypeConfiguration<ProductCategory>
{
    public void Configure(EntityTypeBuilder<ProductCategory> b)
    {
        b.ToTable("ProductCategories");
        b.HasKey(x => new { x.ProductId, x.CategoryId });
        b.HasIndex(x => x.CategoryId);
        b.HasOne(x => x.Product).WithMany(x => x.Categories).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Category).WithMany(x => x.Products).HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    public void Configure(EntityTypeBuilder<Tag> b)
    {
        b.ToTable("Tags");
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Group).HasMaxLength(50).IsRequired();
        b.HasIndex(x => x.Group);
        b.Property(x => x.Slug).HasMaxLength(255).IsRequired();
        b.HasIndex(x => x.Slug).IsUnique();
        b.Property(x => x.NameVi).HasMaxLength(255).IsRequired();
        b.Property(x => x.NameEn).HasMaxLength(255);
    }
}

internal class ProductTagConfiguration : IEntityTypeConfiguration<ProductTag>
{
    public void Configure(EntityTypeBuilder<ProductTag> b)
    {
        b.ToTable("ProductTags");
        b.HasKey(x => new { x.ProductId, x.TagId });
        b.HasIndex(x => x.TagId);
        b.HasOne(x => x.Product).WithMany(x => x.Tags).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Tag).WithMany(x => x.Products).HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class ProductVariantConfiguration : IEntityTypeConfiguration<ProductVariant>
{
    public void Configure(EntityTypeBuilder<ProductVariant> b)
    {
        b.ToTable("ProductVariants", t =>
        {
            t.HasCheckConstraint("CK_ProductVariants_Price", "price >= 0");
            t.HasCheckConstraint("CK_ProductVariants_Stock", "stock >= 0");
        });
        b.Property(x => x.Sku).HasMaxLength(64).IsRequired();
        // not unique: the source shop reuses codes (SK-OZA-041 is on two products), so variants are identified by Id
        b.HasIndex(x => x.Sku);
        b.Property(x => x.NameVi).HasMaxLength(100).IsRequired();
        b.Property(x => x.NameEn).HasMaxLength(100);
        b.Property(x => x.Price).HasColumnType("decimal(18,2)");
        b.HasIndex(x => x.ProductId);
        b.HasOne(x => x.Product).WithMany(x => x.Variants).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class ProductImageConfiguration : IEntityTypeConfiguration<ProductImage>
{
    public void Configure(EntityTypeBuilder<ProductImage> b)
    {
        b.ToTable("ProductImages");
        b.Property(x => x.Url).HasMaxLength(500).IsRequired();
        b.HasIndex(x => new { x.ProductId, x.SortOrder });
        b.HasOne(x => x.Product).WithMany(x => x.Images).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class AttributeDefinitionConfiguration : IEntityTypeConfiguration<AttributeDefinition>
{
    public void Configure(EntityTypeBuilder<AttributeDefinition> b)
    {
        b.ToTable("Attributes");
        b.Property(x => x.Code).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
        b.Property(x => x.NameVi).HasMaxLength(255).IsRequired();
        b.Property(x => x.NameEn).HasMaxLength(255);
        // stored as text ("Number", "Scale") so the table is readable in SQL
        b.Property(x => x.DataType).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Unit).HasMaxLength(16);
    }
}

internal class ProductAttributeValueConfiguration : IEntityTypeConfiguration<ProductAttributeValue>
{
    public void Configure(EntityTypeBuilder<ProductAttributeValue> b)
    {
        b.ToTable("ProductAttributeValues");
        // one value per attribute per product
        b.HasKey(x => new { x.ProductId, x.AttributeId });
        b.Property(x => x.NumberValue).HasColumnType("decimal(18,4)");
        // range filters such as "alcohol below 12%" look up by attribute, then by value
        b.HasIndex(x => new { x.AttributeId, x.NumberValue });
        b.HasOne(x => x.Product).WithMany(x => x.Attributes).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        // an attribute still used by products cannot be deleted
        b.HasOne(x => x.Attribute).WithMany().HasForeignKey(x => x.AttributeId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal class SearchSynonymConfiguration : IEntityTypeConfiguration<SearchSynonym>
{
    public void Configure(EntityTypeBuilder<SearchSynonym> b)
    {
        b.ToTable("SearchSynonyms");
        // stored as text ("Category", "Filler") so the table is readable in SQL
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        // compared by content, otherwise every seed row looks changed and each migration rewrites them all
        b.Property(x => x.Triggers).HasColumnType("text[]").IsRequired()
            .Metadata.SetValueComparer(new ValueComparer<List<string>>(
                (a, b) => a!.SequenceEqual(b!),
                list => list.Aggregate(0, (hash, item) => HashCode.Combine(hash, item.GetHashCode())),
                list => list.ToList()));
        b.Property(x => x.Target).HasMaxLength(255);
        b.Property(x => x.Note).HasMaxLength(500);
        // the search reads only the active rules
        b.HasIndex(x => x.IsActive);
        b.HasData(SearchSynonymSeed.Rules);
    }
}
