using Microsoft.EntityFrameworkCore;
using Production.Domain.Entities.Catalog;
using Production.Infrastructure.Data.Configurations;
using Production.Infrastructure.Data.Configurations.Catalog;

namespace product.Infrastructure.Data;

public class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options) { }

    public DbSet<Production.Domain.Entities.Product> Products { get; set; } = null!;
    public DbSet<Brand> Brands { get; set; } = null!;
    public DbSet<Category> Categories { get; set; } = null!;
    public DbSet<Tag> Tags { get; set; } = null!;
    public DbSet<ProductVariant> ProductVariants { get; set; } = null!;
    public DbSet<ProductImage> ProductImages { get; set; } = null!;
    public DbSet<AttributeDefinition> Attributes { get; set; } = null!;
    public DbSet<ProductAttributeValue> ProductAttributeValues { get; set; } = null!;
    public DbSet<SearchSynonym> SearchSynonyms { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfiguration(new ProductConfiguration());
        // catalog tables: every configuration in the Configurations.Catalog namespace
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly,
            t => t.Namespace == typeof(BrandConfiguration).Namespace);

        modelBuilder.Entity<Production.Domain.Entities.Product>()
            .HasIndex(p => new { p.CreatedAt, p.Id })
                .HasDatabaseName("IX_Product_Date_Id");

    }

}