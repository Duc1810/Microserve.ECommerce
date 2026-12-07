namespace Production.Domain.Entities.Catalog;

/// <summary>Tree of categories, e.g. "Daiginjo / Junmai Daiginjo" > "Junmai Daiginjo".</summary>
public class Category
{
    public int Id { get; set; }
    public int? ParentId { get; set; }
    public string Slug { get; set; } = default!;
    public string NameVi { get; set; } = default!;
    public string? NameEn { get; set; }
    public int SortOrder { get; set; }

    public Category? Parent { get; set; }
    public List<Category> Children { get; set; } = new();
    public List<ProductCategory> Products { get; set; } = new();
}
