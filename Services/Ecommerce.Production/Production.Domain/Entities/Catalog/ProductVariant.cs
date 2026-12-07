namespace Production.Domain.Entities.Catalog;

/// <summary>One sellable version of a product, e.g. the 720ml bottle. Each has its own SKU, price and stock.</summary>
public class ProductVariant
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public string Sku { get; set; } = default!;

    /// <summary>Label shown to the shopper, e.g. "720ml".</summary>
    public string NameVi { get; set; } = default!;
    public string? NameEn { get; set; }

    public decimal Price { get; set; }
    public int Stock { get; set; }
    public int SortOrder { get; set; }

    public Product Product { get; set; } = default!;
}
