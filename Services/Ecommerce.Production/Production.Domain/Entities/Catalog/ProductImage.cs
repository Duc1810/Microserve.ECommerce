namespace Production.Domain.Entities.Catalog;

public class ProductImage
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public string Url { get; set; } = default!;
    public int SortOrder { get; set; }

    public Product Product { get; set; } = default!;
}
