namespace Production.Domain.Entities.Catalog;

/// <summary>Manufacturer of a product. For sake this is the brewery.</summary>
public class Brand
{
    public int Id { get; set; }
    public string Slug { get; set; } = default!;
    public string NameVi { get; set; } = default!;
    public string? NameEn { get; set; }

    /// <summary>Where the brand produces, e.g. "NIIGATA". Shoppers search by it.</summary>
    public string? Region { get; set; }

    public List<Product> Products { get; set; } = new();
}
