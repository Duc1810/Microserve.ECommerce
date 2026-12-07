using Production.Application.Search;
using Production.Domain.Entities.Catalog;
using Xunit;

namespace Production.Tests.Search;

/// <summary>Rules from the SearchSynonyms table: abbreviations, category wishes, and how bad rules are contained.</summary>
public class SearchRulesTests
{
    private static readonly Guid Dassai = Guid.NewGuid();
    private static readonly Guid Umeshu = Guid.NewGuid();
    private static readonly Guid Champagne = Guid.NewGuid();
    private static readonly Guid Cdp = Guid.NewGuid();

    private const int JunmaiDaiginjo = 50, Sweet = 51, Gift = 22;

    private static QueryAnalyzer Analyzer(SearchRules? rules = null)
    {
        var products = new List<CatalogProduct>
        {
            new(Dassai, "RƯỢU DASSAI 45 JUNMAI DAIGINJO", null, new[] { "Junmai Daiginjo" }),
            new(Umeshu, "RƯỢU MƠ UMESHU", null, new[] { "Vị ngọt" }),
            new(Champagne, "Rượu vang Pháp Champagne Lanson", null, new[] { "Champagne" }),
            new(Cdp, "Rượu vang Pháp La Fiole Du Pape Châteauneuf-du-Pape", null, new[] { "Vang đỏ Pháp" }),
            new(Guid.NewGuid(), "RƯỢU KURA HOSHI", null, new[] { "Junmai" }), // "kura" is a name word
        };
        for (var i = 0; i < 40; i++)
            products.Add(new CatalogProduct(Guid.NewGuid(), $"RƯỢU SAKE MẪU {i}", null, new[] { "Junmai" }));

        var categories = new List<CatalogCategory>
        {
            new(JunmaiDaiginjo, "Junmai Daiginjo", "Junmai Daiginjo", new[] { Dassai }),
            new(Sweet, "Vị ngọt", "Sweet", new[] { Umeshu }),
            new(Gift, "Dịp đặc biệt / Quà tặng", "Celebration/Gift", new[] { Champagne }),
        };
        var provider = new CatalogVocabularyProvider();
        provider.Replace(CatalogVocabulary.Build(products, categories, rules));
        return new QueryAnalyzer(provider);
    }

    private static SearchRules Rules(params SynonymDefinition[] definitions) => SearchRules.From(definitions);

    [Theory]
    [InlineData("jdg")]
    [InlineData("JDG ngon")]
    public void Abbreviation_is_expanded_and_then_matches_the_category(string query)
    {
        var plan = Analyzer().Analyze(query);

        Assert.Equal(QueryType.Category, plan.Type);
        Assert.Equal(JunmaiDaiginjo, plan.CategoryId);
        Assert.Contains(plan.Reasons, r => r.StartsWith("abbreviation"));
    }

    [Fact]
    public void Abbreviation_only_replaces_whole_words()
    {
        var plan = Analyzer().Analyze("jdgx");

        Assert.DoesNotContain(plan.Reasons, r => r.StartsWith("abbreviation"));
    }

    [Fact]
    public void Abbreviation_is_ignored_when_a_product_name_uses_the_word()
    {
        var rules = Rules(new SynonymDefinition(SynonymKind.Abbreviation, "junmai daiginjo", new[] { "kura" }));

        var plan = Analyzer(rules).Analyze("kura");

        Assert.DoesNotContain(plan.Reasons, r => r.StartsWith("abbreviation"));
    }

    [Fact]
    public void Abbreviation_with_hyphenated_target_finds_the_wine()
    {
        var plan = Analyzer().Analyze("vang cdp");

        Assert.Contains(Cdp, plan.PinnedIds);
    }

    [Theory]
    [InlineData("quà biếu sếp", Gift)]
    [InlineData("sake ngọt cho nữ", Sweet)]
    [InlineData("sake ngot", Sweet)] // unaccented
    public void Wish_points_at_its_category(string query, int category)
    {
        Assert.Equal(category, Analyzer().Analyze(query).CategoryId);
    }

    [Fact]
    public void Occasion_is_a_preference_not_a_filter()
    {
        var plan = Analyzer().Analyze("champagne mừng sinh nhật");

        Assert.Null(plan.CategoryName);                 // the champagnes are not tagged as gifts
        Assert.Contains("quà tặng", plan.LexicalText);
        Assert.DoesNotContain("sinh", plan.KeyTerms);   // "sinh" alone matched "sinh ra" in descriptions
        Assert.Contains("champagne", plan.KeyTerms);
    }

    [Fact]
    public void Trigger_inside_a_longer_trigger_does_not_fire()
    {
        var plan = Analyzer().Analyze("vang uống với bít tết");

        Assert.DoesNotContain(plan.Reasons, r => r.Contains("\"tết\""));
        Assert.Contains("thịt bò steak", plan.LexicalText);
    }

    [Fact]
    public void Rule_for_a_missing_category_is_skipped_and_reported()
    {
        var rules = Rules(
            new SynonymDefinition(SynonymKind.Category, "Danh mục đã xoá", new[] { "cũ" }),
            new SynonymDefinition(SynonymKind.Category, "Vị ngọt", new[] { "ngọt" }));
        var products = new[] { new CatalogProduct(Umeshu, "RƯỢU MƠ UMESHU", null, new[] { "Vị ngọt" }) };
        var categories = new[] { new CatalogCategory(Sweet, "Vị ngọt", "Sweet", new[] { Umeshu }) };

        var vocabulary = CatalogVocabulary.Build(products, categories, rules);

        Assert.Equal(new[] { "Danh mục đã xoá" }, vocabulary.SkippedRuleTargets);
        Assert.Single(vocabulary.Rules.Synonyms); // the valid rule still works
    }

    [Fact]
    public void Filler_words_come_from_the_rules()
    {
        var rules = Rules(new SynonymDefinition(SynonymKind.Filler, null, new[] { "umeshu" }));

        var plan = Analyzer(rules).Analyze("rượu mơ umeshu");

        Assert.DoesNotContain("umeshu", plan.LexicalText);
    }

    [Fact]
    public void Triggers_are_normalized_when_rules_are_built()
    {
        var rules = Rules(new SynonymDefinition(SynonymKind.Abbreviation, "junmai daiginjo", new[] { "  JDG " }));

        Assert.True(rules.Abbreviations.ContainsKey("jdg"));
    }

    [Fact]
    public void Default_rules_seed_every_kind()
    {
        var kinds = DefaultSearchRules.Definitions.Select(d => d.Kind).Distinct();

        Assert.Equal(Enum.GetValues<SynonymKind>().OrderBy(k => k), kinds.OrderBy(k => k));
    }
}
