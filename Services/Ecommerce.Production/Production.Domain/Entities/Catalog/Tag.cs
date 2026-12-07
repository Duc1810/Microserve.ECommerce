namespace Production.Domain.Entities.Catalog;

/// <summary>
/// Free label grouped by meaning, e.g. Group "flavor": "Vị ngọt / Sweet",
/// Group "occasion": "Quà tặng / Gift". Lets search understand what the shopper wants.
/// </summary>
public class Tag
{
    public int Id { get; set; }
    public string Group { get; set; } = default!;
    public string Slug { get; set; } = default!;
    public string NameVi { get; set; } = default!;
    public string? NameEn { get; set; }
    public int SortOrder { get; set; }

    public List<ProductTag> Products { get; set; } = new();
}
