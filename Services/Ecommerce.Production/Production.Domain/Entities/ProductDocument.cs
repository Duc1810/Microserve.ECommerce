using Production.Domain.Entities.Catalog;

namespace Production.Domain.Entities;

public class ProductDocument
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? NameEn { get; set; }
    public string? Brand { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int Quantity { get; set; }
    public string ImageFile { get; set; } = string.Empty;
    public List<string> Category { get; set; } = new();
    /// <summary>Variant codes such as SK-OZA-041; matched exactly.</summary>
    public List<string> Skus { get; set; } = new();
    /// <summary>Everything else a shopper may type: brand, region, attributes, both descriptions.</summary>
    public string SearchText { get; set; } = string.Empty;
    /// <summary>Alcohol by volume in percent (attribute alcohol_pct); filterable as a range.</summary>
    public decimal? AlcoholPct { get; set; }
    /// <summary>Wine region or origin as written by the shop, e.g. "Pauillac, Bordeaux"; filtered by words.</summary>
    public string? Region { get; set; }
    /// <summary>Grape varieties as written by the shop, e.g. "70% Cabernet Sauvignon 30% Merlot"; filtered by words.</summary>
    public string? Grapes { get; set; }
    public bool InStock => Quantity > 0;
    public DateTime IndexedAt { get; set; } = DateTime.UtcNow;
    public float[]? Vector { get; set; }
    /// <summary>Text that is embedded. Same composition as search-eval/eval-quality.py, so offline numbers carry over.</summary>
    public string SemanticText { get; set; } = string.Empty;

    /// <summary>Expects Brand, Variants and Attributes.Attribute to be loaded; missing ones are left out.</summary>
    public static ProductDocument FromProduct(Product product, float[]? vector = null)
    {
        var name = product.NameVi ?? product.Name;
        var brand = product.Brand?.NameEn ?? product.Brand?.NameVi;
        var region = product.Brand?.Region;
        var categories = string.Join(", ", product.Category);
        var attributes = string.Join(". ", product.Attributes
            .Where(a => a.Attribute is not null)
            .Select(a => (a.Attribute.Code, Value: a.TextVi ?? a.TextEn ?? a.NumberValue?.ToString("0.##")))
            .Where(a => a.Value is not null)
            .Select(a => $"{a.Code}: {a.Value}"));
        var descriptionVi = product.DescriptionVi ?? product.Description;
        // tags such as "Sake đạt giải thưởng" were invisible to search before (no field held them)
        var tags = string.Join(", ", product.Tags
            .Where(t => t.Tag is not null)
            .SelectMany(t => new[] { t.Tag.NameVi, t.Tag.NameEn })
            .Where(n => !string.IsNullOrWhiteSpace(n)));

        return new ProductDocument
        {
            Id = product.Id,
            Name = name,
            NameEn = product.NameEn,
            Brand = brand,
            Description = product.Description,
            Price = product.Price,
            Quantity = product.Quantity,
            Category = product.Category,
            Skus = product.Variants.Select(v => v.Sku).Distinct().ToList(),
            ImageFile = product.ImageFile ?? string.Empty,
            IndexedAt = DateTime.UtcNow,
            AlcoholPct = NumberOf(product, AttributeCodes.AlcoholPct),
            Region = TextOf(product, AttributeCodes.WineRegion) ?? TextOf(product, AttributeCodes.SourceRegion) ?? region,
            Grapes = TextOf(product, AttributeCodes.GrapeVariety),
            Vector = vector,
            SearchText = Join(" ", product.NameEn, brand, region, categories, tags, attributes, descriptionVi, product.DescriptionEn),
            SemanticText = Join(". ", name, product.NameEn, brand, region, categories, attributes,
                Truncate(descriptionVi, 600), Truncate(product.DescriptionEn, 300))
        };
    }

    private static decimal? NumberOf(Product product, string code) =>
        product.Attributes.FirstOrDefault(a => a.Attribute?.Code == code)?.NumberValue;

    private static string? TextOf(Product product, string code)
    {
        var value = product.Attributes.FirstOrDefault(a => a.Attribute?.Code == code);
        var text = value?.TextVi ?? value?.TextEn;
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private static string Join(string separator, params string?[] parts) =>
        string.Join(separator, parts.Where(p => !string.IsNullOrWhiteSpace(p)));

    private static string? Truncate(string? text, int length) =>
        text is null || text.Length <= length ? text : text[..length];
}
