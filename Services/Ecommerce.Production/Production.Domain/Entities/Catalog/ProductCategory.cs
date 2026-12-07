namespace Production.Domain.Entities.Catalog;

public class ProductCategory
{
    public Guid ProductId { get; set; }
    public int CategoryId { get; set; }

    public Product Product { get; set; } = default!;
    public Category Category { get; set; } = default!;
}
