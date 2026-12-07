using Production.Domain.Entities.Catalog;

namespace Production.Application.Search;

/// <summary>One rule as stored: what kind it is, what it points at, and every wording that triggers it.</summary>
public sealed record SynonymDefinition(SynonymKind Kind, string? Target, IReadOnlyList<string> Triggers)
{
    public static SynonymDefinition From(SearchSynonym entity) => new(entity.Kind, entity.Target, entity.Triggers);
}

/// <summary>
/// A shopper wording that the catalog never uses. Either it points at a category/tag by its Vietnamese
/// name, or it adds the catalog's own words to the query ("ốc" -> "hải sản", which descriptions use).
/// </summary>
public sealed record SynonymRule(IReadOnlyList<string> Triggers, string? CategoryName = null, string? Expansion = null);

/// <param name="Word">Folded word every result of the line contains, e.g. "sake" or "vang".</param>
public sealed record ProductLineRule(IReadOnlyList<string> Triggers, string Word);

/// <summary>
/// The query rules in the shape the analyzer reads them, built once per vocabulary refresh
/// so that a search never touches the database.
/// </summary>
public sealed class SearchRules
{
    public static SearchRules Default { get; } = From(DefaultSearchRules.Definitions);

    /// <summary>Folded short form -> full words: "jdg" -> "junmai daiginjo".</summary>
    public IReadOnlyDictionary<string, string> Abbreviations { get; }

    /// <summary>Category and expansion rules, in the order they were defined.</summary>
    public IReadOnlyList<SynonymRule> Synonyms { get; }

    /// <summary>Normalized words with diacritics, e.g. "để" but not "dễ".</summary>
    public IReadOnlySet<string> FillerWords { get; }

    /// <summary>Wordings that choose a product line, each with the folded word every result must contain.</summary>
    public IReadOnlyList<ProductLineRule> ProductLines { get; }

    private SearchRules(IReadOnlyDictionary<string, string> abbreviations, IReadOnlyList<SynonymRule> synonyms,
        IReadOnlySet<string> fillerWords, IReadOnlyList<ProductLineRule> productLines)
    {
        Abbreviations = abbreviations;
        Synonyms = synonyms;
        FillerWords = fillerWords;
        ProductLines = productLines;
    }

    public static SearchRules From(IEnumerable<SynonymDefinition> definitions)
    {
        var abbreviations = new Dictionary<string, string>();
        var synonyms = new List<SynonymRule>();
        var fillerWords = new HashSet<string>();
        var productLines = new List<ProductLineRule>();

        foreach (var rule in definitions)
        {
            var triggers = rule.Triggers.Select(VietnameseText.Normalize).Where(t => t.Length > 0).Distinct().ToList();
            switch (rule.Kind)
            {
                case SynonymKind.Abbreviation when rule.Target is not null:
                    foreach (var trigger in triggers) abbreviations.TryAdd(VietnameseText.Fold(trigger), rule.Target);
                    break;
                case SynonymKind.Category when rule.Target is not null:
                    synonyms.Add(new SynonymRule(triggers, CategoryName: rule.Target));
                    break;
                case SynonymKind.Expansion when rule.Target is not null:
                    synonyms.Add(new SynonymRule(triggers, Expansion: rule.Target));
                    break;
                case SynonymKind.Filler:
                    fillerWords.UnionWith(triggers);
                    break;
                case SynonymKind.ProductLine when rule.Target is not null:
                    productLines.Add(new ProductLineRule(triggers, VietnameseText.Fold(rule.Target.Trim())));
                    break;
            }
        }
        return new SearchRules(abbreviations, synonyms, fillerWords, productLines);
    }

    /// <summary>The same rules without the category rules whose target the catalog does not have.</summary>
    public SearchRules WithoutUnknownCategories(Func<string, bool> categoryExists, out IReadOnlyList<string> skipped)
    {
        var unknown = Synonyms
            .Where(r => r.CategoryName is not null && !categoryExists(r.CategoryName))
            .ToList();
        skipped = unknown.Select(r => r.CategoryName!).Distinct().ToList();
        return unknown.Count == 0 ? this : new SearchRules(Abbreviations, Synonyms.Except(unknown).ToList(), FillerWords, ProductLines);
    }
}
