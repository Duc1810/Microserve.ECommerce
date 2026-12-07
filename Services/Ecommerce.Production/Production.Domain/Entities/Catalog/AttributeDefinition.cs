namespace Production.Domain.Entities.Catalog;

/// <summary>
/// Definition of a product property that is not a column, e.g. "alcohol_pct" (number, %)
/// or "sweetness" (scale 1-5). New kinds of goods add rows here instead of new columns.
/// </summary>
public class AttributeDefinition
{
    public int Id { get; set; }
    public string Code { get; set; } = default!;
    public string NameVi { get; set; } = default!;
    public string? NameEn { get; set; }
    public AttributeDataType DataType { get; set; }
    public string? Unit { get; set; }
    public int SortOrder { get; set; }
}

public enum AttributeDataType
{
    Number = 1,
    Text = 2,
    /// <summary>Whole number from 1 to 5, stored in NumberValue.</summary>
    Scale = 3
}
