namespace Production.Domain.Entities.Catalog;

/// <summary>Value of one attribute for one product. Number and scale use NumberValue, text uses TextVi/TextEn.</summary>
public class ProductAttributeValue
{
    public Guid ProductId { get; set; }
    public int AttributeId { get; set; }
    public decimal? NumberValue { get; set; }
    public string? TextVi { get; set; }
    public string? TextEn { get; set; }

    public Product Product { get; set; } = default!;
    public AttributeDefinition Attribute { get; set; } = default!;
}
