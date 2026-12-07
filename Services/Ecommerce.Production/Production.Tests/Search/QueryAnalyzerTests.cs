using System.Text;
using Production.Application.Search;
using Xunit;

namespace Production.Tests.Search;

/// <summary>
/// Each test pins one decision of the query analyzer, using wordings measured with search-eval (layer L8).
/// The catalog is padded so that common words ("rượu", "vang", "sake") are as common as in the real 74 products.
/// </summary>
public class QueryAnalyzerTests
{
    private static readonly Guid DauzacMargaux = Guid.NewGuid();
    private static readonly Guid DDeDauzac = Guid.NewGuid();
    private static readonly Guid AuroreDeDauzac = Guid.NewGuid();
    private static readonly Guid Minuty = Guid.NewGuid();
    private static readonly Guid NinkiSparkling = Guid.NewGuid();
    private static readonly Guid NigoriA = Guid.NewGuid();
    private static readonly Guid NigoriB = Guid.NewGuid();

    private readonly QueryAnalyzer _analyzer;

    public QueryAnalyzerTests()
    {
        var reds = new[] { DauzacMargaux, DDeDauzac, AuroreDeDauzac };
        var products = new List<CatalogProduct>
        {
            new(DauzacMargaux, "Rượu Vang Pháp Chateau Dauzac Margaux", null, new[] { "Vang đỏ Pháp" }),
            new(DDeDauzac, "Rượu vang Pháp D De Dauzac", null, new[] { "Vang đỏ Pháp" }),
            new(AuroreDeDauzac, "Rượu vang Pháp Aurore De Dauzac 2015", null, new[] { "Vang đỏ Pháp" }),
            new(Minuty, "Rượu Vang Hồng M Minuty 2018", null, new[] { "Vang hồng Pháp" }, "Rất hợp với hải sản."),
            new(NinkiSparkling, "RƯỢU NINKI ICHI SPARKLING BRUT KARAGUCHI", "Ninki Ichi Sparkling Brut", new[] { "Sparkling" }),
            new(NigoriA, "RƯỢU KIKU-MASAMUNE NIGORI", null, new[] { "Nigori" }),
            new(NigoriB, "RƯỢU TSUCHIDA NIGORI", null, new[] { "Nigori" }),
            new(Guid.NewGuid(), "RƯỢU KAGIYA MUROKA JUNMAI RED LABEL", null, new[] { "Junmai" }),
            new(Guid.NewGuid(), "RƯỢU AFURI RINGOSAN 77 JUNMAI GINJO", null, new[] { "Junmai Ginjo" },
                "Đoạt giải Vàng tại cuộc thi Kura Master 2024 tại Pháp."),
            new(Guid.NewGuid(), "RƯỢU AFURI JUNMAI YAMAHAIJIKOMI OMACHI", null, new[] { "Junmai" },
                "Đoạt giải Bạch Kim Kura Master 2023 tại Pháp."),
        };
        // padding: about 70 products in total, like the real catalog
        for (var i = 0; i < 35; i++)
            products.Add(new CatalogProduct(Guid.NewGuid(), $"RƯỢU SAKE JUNMAI MẪU {i}", null, new[] { "Junmai" }));
        for (var i = 0; i < 28; i++)
            products.Add(new CatalogProduct(Guid.NewGuid(), $"Rượu Vang Pháp Mẫu {i}", null, new[] { "Vang đỏ Pháp" }));

        var wines = products.Where(p => p.NameVi.Contains("Vang", StringComparison.OrdinalIgnoreCase)).Select(p => p.Id).ToList();
        var categories = new List<CatalogCategory>
        {
            new(100, "Rượu vang", "Wine", wines, IsGroup: true), // parent of 102 and 104
            new(102, "Vang đỏ Pháp", "French Red Wine", reds),
            new(104, "Vang hồng Pháp", "French Rosé Wine", new[] { Minuty }),
            new(34, "Sparkling (sake có ga)", "Sparkling", new[] { NinkiSparkling }),
            new(35, "Nigori (sake đục)", "Nigori", new[] { NigoriA, NigoriB }),
            new(22, "Dịp đặc biệt / Quà tặng", "Celebration/Gift", new[] { Minuty }),
            new(30, "Hương hoa quả & Thơm nồng", "Fruity & Aromatic", new[] { NinkiSparkling }),
            new(36, "Koshu (sake ủ lâu năm)", "Koshu (Aged sake)", new[] { NigoriB }),
            new(4, "Sake đạt giải thưởng", "Award-winning Sake", new[] { NinkiSparkling, NigoriA }, IsTag: true),
        };

        var provider = new CatalogVocabularyProvider();
        provider.Replace(CatalogVocabulary.Build(products, categories));
        _analyzer = new QueryAnalyzer(provider);
    }

    [Theory]
    [InlineData("SK-OZA-041")]
    [InlineData("sk oza 041")]
    [InlineData("SK-KHONG-TON-TAI")]
    [InlineData("  sk-oza-041 ")]
    public void Product_code_is_searched_by_exact_match_only(string query)
    {
        var plan = _analyzer.Analyze(query);

        Assert.Equal(QueryType.Sku, plan.Type);
        Assert.Equal(0, plan.Weights.Vector); // vectors cut "SK-OZA-041" into meaningless pieces
    }

    [Theory]
    [InlineData("kiku-masamune")]
    [InlineData("junmai-daiginjo")]
    public void Hyphenated_brand_names_are_not_product_codes(string query)
    {
        Assert.NotEqual(QueryType.Sku, _analyzer.Analyze(query).Type);
    }

    [Fact]
    public void Unaccented_query_is_restored_and_mapped_to_its_category()
    {
        var plan = _analyzer.Analyze("sake duc");

        Assert.Equal("sake đục", plan.RestoredText);
        Assert.Equal(QueryType.Category, plan.Type);
        Assert.Equal(35, plan.CategoryId);
        Assert.Equal(new[] { NigoriA, NigoriB }, plan.CategoryProductIds);
    }

    [Fact]
    public void Restoration_learns_from_names_so_co_ga_stays_a_drink()
    {
        // learning from descriptions turned this into "sake có gà" (chicken)
        var plan = _analyzer.Analyze("sake co ga");

        Assert.Equal("sake có ga", plan.RestoredText);
        Assert.Equal(34, plan.CategoryId);
    }

    [Fact]
    public void A_word_pair_resolves_an_ambiguous_syllable()
    {
        // "do" alone could be đỏ, độ or đo; "vang do" in this catalog can only be "vang đỏ"
        var plan = _analyzer.Analyze("ruou vang do phap");

        Assert.Equal("rượu vang đỏ pháp", plan.RestoredText);
        Assert.Equal(102, plan.CategoryId);
    }

    [Fact]
    public void Longest_category_phrase_wins()
    {
        // "rượu vang" (all wines) and "vang hồng pháp" both match; the more precise one wins
        var plan = _analyzer.Analyze("rượu vang hồng pháp");

        Assert.Equal(104, plan.CategoryId);
    }

    [Fact]
    public void Menu_group_is_never_the_query_category()
    {
        // "wine" is the English name of the group "Rượu vang" (every wine): it must not act as a filter
        var plan = _analyzer.Analyze("white wine from France");

        Assert.NotEqual(100, plan.CategoryId);
        Assert.Equal(QueryType.Free, plan.Type);
    }

    [Fact]
    public void Award_query_finds_the_award_tag()
    {
        // real shopper query that returned 0 award-winning bottles in the top 10: tags were not searched
        var plan = _analyzer.Analyze("chai đạt được giải thưởng");

        Assert.Equal(QueryType.Category, plan.Type);
        Assert.Null(plan.CategoryId); // a tag, not a category
        Assert.Equal("Sake đạt giải thưởng", plan.CategoryName);
        Assert.Equal(new[] { NinkiSparkling, NigoriA }, plan.CategoryProductIds);
    }

    [Fact]
    public void Seafood_words_add_the_catalog_term_and_filler_words_are_dropped()
    {
        // real shopper query: descriptions say "hải sản", never "ốc"; "chai nào hợp với ăn" matched every bottle
        var plan = _analyzer.Analyze("chai nào hợp với ăn ốc");

        Assert.Equal("ốc hải sản", plan.LexicalText);
        Assert.Equal("chai nào hợp với ăn ốc hải sản", plan.VectorText);
    }

    [Fact]
    public void Filler_words_are_matched_with_diacritics()
    {
        // "để" (in order to) is filler, "dễ" (easy) is meaning
        var plan = _analyzer.Analyze("sake dễ để tặng");

        Assert.Contains("dễ", plan.LexicalText.Split(' '));
        Assert.DoesNotContain("để", plan.LexicalText.Split(' '));
    }

    [Fact]
    public void Unaccented_synonym_still_maps_to_its_category()
    {
        var plan = _analyzer.Analyze("qua bieu sep");

        Assert.Equal(22, plan.CategoryId);
    }

    [Theory]
    [InlineData("hương hoa quả và thơm nồng")] // real shopper query: "và" where the name has "&"
    [InlineData("fruity and aromatic")]
    public void And_matches_the_ampersand_in_a_category_name(string query)
    {
        Assert.Equal(30, _analyzer.Analyze(query).CategoryId);
    }

    [Fact]
    public void Key_terms_skip_common_words_and_fix_long_typos()
    {
        // real shopper query: "Kura Master" typed as "Kure Mester"; "pháp" is in every wine, so it cannot gate
        var plan = _analyzer.Analyze("Kure Mester 2024 tại Pháp");

        Assert.Equal(new[] { "master", "2024" }, plan.KeyTerms); // "kure": 4 letters, too short to correct
        Assert.Equal(1, plan.MinKeyTermMatches);
    }

    [Fact]
    public void Synonym_expansion_is_a_phrase_key_term()
    {
        // "hải" and "sản" alone are common; the phrase "hải sản" is rare and decides which bottles match
        var plan = _analyzer.Analyze("chai nào hợp với ăn ốc");

        Assert.Equal(new[] { "hai san" }, plan.KeyTerms);
        Assert.Empty(plan.UnknownTerms); // "ốc" is too short to call unknown
    }

    [Fact]
    public void Words_the_catalog_never_uses_are_reported()
    {
        // a wine shop has no Heineken: results may be shown, but only as related suggestions
        var plan = _analyzer.Analyze("bia Heineken");

        Assert.Contains("heineken", plan.UnknownTerms);
        Assert.Empty(plan.KeyTerms);
    }

    [Theory]
    [InlineData("red wine", 102)]      // part of "French Red Wine"
    [InlineData("vang đỏ ngon", 102)]  // part of "Vang đỏ Pháp"
    public void A_run_of_words_unique_to_one_category_matches_it(string query, int category)
    {
        Assert.Equal(category, _analyzer.Analyze(query).CategoryId);
    }

    [Fact]
    public void Filler_words_do_not_block_a_name_pin()
    {
        // "dauzac" alone is in three names; with "margaux" it names one bottle even inside a sentence
        var plan = _analyzer.Analyze("chai dauzac margaux");

        Assert.Equal(new[] { DauzacMargaux }, plan.PinnedIds);
    }

    [Fact]
    public void Aging_question_maps_to_aged_sake_and_small_numbers_are_not_key_terms()
    {
        // real shopper query: "4" matched 28 bottles through scores such as "body: 4"
        var plan = _analyzer.Analyze("chai nào ủ 4 tới 5 năm");

        Assert.Equal(36, plan.CategoryId);
        Assert.DoesNotContain("4", plan.KeyTerms);
        Assert.DoesNotContain("5", plan.KeyTerms);
    }

    [Fact]
    public void One_key_term_never_pins_a_product()
    {
        // "red" alone pinned "KAGIYA ... RED LABEL" and hid every red wine
        var plan = _analyzer.Analyze("red wine");

        Assert.Empty(plan.PinnedIds);
        Assert.Equal(102, plan.CategoryId);
    }

    [Fact]
    public void English_category_name_is_understood()
    {
        var plan = _analyzer.Analyze("French Rosé Wine");

        Assert.Equal(104, plan.CategoryId);
    }

    [Fact]
    public void Distinctive_words_pin_the_named_product()
    {
        var plan = _analyzer.Analyze("dauzac margaux");

        Assert.Equal(QueryType.Name, plan.Type);
        Assert.Equal(new[] { DauzacMargaux }, plan.PinnedIds);
    }

    [Fact]
    public void Filtered_bottle_name_stays_a_name_even_when_it_contains_a_category()
    {
        var plan = _analyzer.Analyze("ninki ichi sparkling brut karaguchi dưới 15%");
        Assert.Equal(QueryType.Name, plan.Type);
        Assert.Equal(new[] { NinkiSparkling }, plan.PinnedIds);
        Assert.True(plan.Filter!.MaxAlcoholExclusive);
    }

    [Fact]
    public void Context_repairs_catalog_spelling()
    {
        Assert.Contains("sốt kem", _analyzer.Analyze("rượu hợp món sốt kem").EvidencePhrases!);
        Assert.Contains("hải sản", _analyzer.Analyze("rượu ăn với hải sải").RestoredText);
        Assert.Contains("hải sản", _analyzer.Analyze("rượu ăn với hai sản").RestoredText);
        Assert.Equal("sake junmai", _analyzer.Analyze("sakee junmai").RestoredText);
    }

    [Fact]
    public void Common_words_never_pin_products()
    {
        var plan = _analyzer.Analyze("rượu vang pháp");

        Assert.Empty(plan.PinnedIds);
    }

    [Fact]
    public void Composed_and_decomposed_unicode_give_the_same_plan()
    {
        var composed = "vang hồng pháp";
        var decomposed = composed.Normalize(NormalizationForm.FormD); // how some phone keyboards send it

        Assert.NotEqual(composed, decomposed);
        Assert.Equal(_analyzer.Analyze(composed), _analyzer.Analyze(decomposed), new PlanComparer());
    }

    [Fact]
    public void Empty_vocabulary_still_answers_with_a_free_search()
    {
        var plan = new QueryAnalyzer(new CatalogVocabularyProvider()).Analyze("anything");

        Assert.Equal(QueryType.Free, plan.Type);
        Assert.Equal(SearchWeights.Default, plan.Weights);
    }

    private sealed class PlanComparer : IEqualityComparer<QueryPlan>
    {
        public bool Equals(QueryPlan? a, QueryPlan? b) =>
            a!.Type == b!.Type && a.Text == b.Text && a.RestoredText == b.RestoredText
            && a.CategoryId == b.CategoryId && a.PinnedIds.SequenceEqual(b.PinnedIds);

        public int GetHashCode(QueryPlan plan) => plan.Type.GetHashCode();
    }

    [Fact]
    public void Product_line_word_restricts_results_even_though_it_is_common()
    {
        // "sake" is in most products, so it can never be a key term, yet it rules out every wine
        var plan = _analyzer.Analyze("sake ăn với hải sản");

        Assert.Contains("sake", plan.LineTerms!);
    }

    [Fact]
    public void Common_word_that_names_no_category_is_not_a_product_line()
    {
        Assert.Empty(_analyzer.Analyze("rượu mẫu ngon").LineTerms!);
    }
}
