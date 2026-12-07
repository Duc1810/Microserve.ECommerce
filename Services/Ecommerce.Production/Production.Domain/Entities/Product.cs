using BuildingBlocks.Observability.BaseEntity;
using Production.Domain.Entities.Catalog;

namespace Production.Domain.Entities;

public class Product :  Entity<Guid>
{
    // ---- Columns read by Cart, Order and gRPC. Kept as they are:
    // Price = cheapest variant, Quantity = total stock of all variants.
    public string Name { get; set; } = default!;
    public List<string> Category { get; set; } = new();
    public string Description { get; set; } = default!;
    public string ImageFile { get; set; } = default!;
    //public string VideoFile { get; set; } = default!;
    public int Quantity { get; set; }
    public bool IsDeleted { get; set; }
    public decimal Price { get; set; }

    // ---- Catalog (Vietnamese / English)
    /// <summary>Null for products created before the catalog model.</summary>
    public string? Slug { get; set; }
    public string? NameVi { get; set; }
    public string? NameEn { get; set; }
    public string? DescriptionVi { get; set; }
    public string? DescriptionEn { get; set; }
    public int? BrandId { get; set; }

    public Brand? Brand { get; set; }
    public List<ProductVariant> Variants { get; set; } = new();
    public List<ProductImage> Images { get; set; } = new();
    public List<ProductCategory> Categories { get; set; } = new();
    public List<ProductTag> Tags { get; set; } = new();
    public List<ProductAttributeValue> Attributes { get; set; } = new();
}
