namespace Production.Domain.Entities.Catalog;

public class ProductTag
{
    public Guid ProductId { get; set; }
    public int TagId { get; set; }

    public Product Product { get; set; } = default!;
    public Tag Tag { get; set; } = default!;
}
