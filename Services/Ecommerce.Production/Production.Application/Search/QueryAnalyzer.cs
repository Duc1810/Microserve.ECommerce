using System.Text.RegularExpressions;

namespace Production.Application.Search;

public interface IQueryAnalyzer
{
    QueryPlan Analyze(string query);
}

/// <summary>Holds the current vocabulary. The sync job swaps in a new snapshot; readers never see a half-built one.</summary>
public sealed class CatalogVocabularyProvider
{
    private volatile CatalogVocabulary _current = CatalogVocabulary.Empty;

    public CatalogVocabulary Current => _current;

    public void Replace(CatalogVocabulary vocabulary) => _current = vocabulary;
}

/// <summary>
/// Decides how a query is searched. Order: cheap and certain checks first, so a product code never
/// reaches the vector search and a category name is never second-guessed by it.
/// The vector "intent guess" was measured and dropped: it scored well on tuning queries but chose
/// wrong categories on new wordings ("sake sủi bọt" -> fruit sake).
/// </summary>
public sealed partial class QueryAnalyzer : IQueryAnalyzer
{
    private readonly CatalogVocabularyProvider _vocabulary;

    public QueryAnalyzer(CatalogVocabularyProvider vocabulary) => _vocabulary = vocabulary;

    public QueryPlan Analyze(string query)
    {
        var text = VietnameseText.Normalize(query);
        var reasons = new List<string>();

        if (SkuPattern().IsMatch(text))
        {
            text = text.Replace(' ', '-');
            reasons.Add("product code: exact match only");
            return new QueryPlan(QueryType.Sku, text, text, text, text, Array.Empty<Guid>(), null, null,
                Array.Empty<Guid>(), SearchWeights.LexicalOnly, reasons, Array.Empty<string>(), 0, Array.Empty<string>());
        }

        var vocabulary = _vocabulary.Current;
        (var filter, text) = QueryFilterExtractor.Extract(text, reasons);
        text = ExpandAbbreviations(text, vocabulary, reasons);
        var restored = vocabulary.Restore(text);
        if (restored != text) reasons.Add($"restored diacritics: \"{restored}\"");

        var (synonymCategory, expansions, triggerWords, matchedTriggers) = ApplySynonyms(text, restored, vocabulary, reasons);
        var vectorText = Join(restored, expansions);
        var meaningful = WithoutFillerWords(restored, vocabulary.Rules.FillerWords);
        var lexicalText = Join(meaningful, expansions);

        // a word that fired a rule is already represented by the rule: "sinh" of "sinh nhật" must not
        // gate on its own, it matched wines whose description says "sinh ra"
        var keyTerms = vocabulary.KeyTerms(Without(meaningful, triggerWords), expansions);

        // without filler words ("chai rượu đào": "chai" is in no name and blocked the pin), then with
        // typos corrected ("sawanoy" -> "sawanoi"), which the key terms already carry
        var pins = vocabulary.PinByName(meaningful);
        // only from two or more key terms: one word ("red" in "red wine") is not a product name
        if (pins.Count == 0 && keyTerms.Count >= 2) pins = vocabulary.PinByName(string.Join(" ", keyTerms));
        if (pins.Count > 0) reasons.Add($"name matches {pins.Count} product(s)");
        var unknown = vocabulary.UnknownTerms(meaningful);
        var lineTerms = vocabulary.LineTerms(restored);
        if (lineTerms.Count > 0) reasons.Add($"product line: {string.Join(", ", lineTerms)}");
        if (unknown.Count > 0) reasons.Add($"unknown to the catalog: {string.Join(", ", unknown)}");
        var minMatches = keyTerms.Count == 0 ? 0 : Math.Max(1, (int)Math.Ceiling(keyTerms.Count * KeyTermShare));
        if (keyTerms.Count > 0) reasons.Add($"key terms: {string.Join(", ", keyTerms)} (need {minMatches})");

        var category = vocabulary.MatchCategory(restored) ?? synonymCategory;
        // A numeric constraint on one identified bottle must not widen to its entire category.
        if (category is not null && (filter.IsEmpty || pins.Count != 1))
        {
            reasons.Add($"{(category.IsTag ? "tag" : "category")}: {category.Name}");
            return new QueryPlan(QueryType.Category, text, restored, lexicalText, vectorText, pins,
                category.IsTag ? null : category.Id, category.Name, category.ProductIds, SearchWeights.CategoryQuery, reasons,
                keyTerms, minMatches, unknown, filter, lineTerms);
        }

        var remaining = Without(meaningful, lineTerms.ToHashSet());
        // A lone word left after stripping filler can change the meaning of a phrase (giải rượu).
        if (VietnameseText.Words(remaining).Count == 1 && meaningful != restored && expansions.Count == 0)
            remaining = restored;
        // In a pairing request the dish name follows the classifier, e.g. món sốt kem.
        if (remaining.StartsWith("món ", StringComparison.Ordinal)) remaining = remaining[4..];
        var evidence = matchedTriggers.Concat(expansions).Append(remaining.Length == 0 ? meaningful : remaining)
            .Select(phrase => string.Join(" ", VietnameseText.Words(phrase)))
            .Where(phrase => phrase.Length > 0).Distinct().ToList();
        var type = pins.Count > 0 ? QueryType.Name : QueryType.Free;
        return new QueryPlan(type, text, restored, lexicalText, vectorText, pins, null, null,
            Array.Empty<Guid>(), SearchWeights.Default, reasons, keyTerms, minMatches, unknown, filter, lineTerms, EvidencePhrases: evidence);
    }

    // a product must contain at least half of the query's key terms (and at least one) to be a real match
    private const double KeyTermShare = 0.5;

    /// <summary>
    /// Triggers are compared with diacritics when the shopper typed them, otherwise without:
    /// "qua tang" still means a gift, but an accented "đỏ" never fires a rule written for "đó".
    /// A trigger inside a longer one that also matched does not fire: "bít tết" is steak, not "tết" (Lunar New Year).
    /// </summary>
    private static (CategoryMatch? Category, List<string> Expansions, HashSet<string> TriggerWords, IEnumerable<string> MatchedTriggers) ApplySynonyms(
        string text, string restored, CatalogVocabulary vocabulary, List<string> reasons)
    {
        var accented = VietnameseText.HasDiacritics(text);
        string Key(string words) => Padded(accented ? VietnameseText.Words(words) : VietnameseText.Tokens(words));
        var haystack = Key(restored);

        var matched = vocabulary.Rules.Synonyms
            .SelectMany(rule => rule.Triggers.Select(trigger => (Rule: rule, Trigger: trigger, Key: Key(trigger))))
            .Where(m => haystack.Contains(m.Key, StringComparison.Ordinal))
            .ToList();
        var fired = matched
            .Where(m => !matched.Any(longer => longer.Key.Length > m.Key.Length && longer.Key.Contains(m.Key, StringComparison.Ordinal)))
            .ToList();
        var triggerWords = fired.SelectMany(m => VietnameseText.Tokens(m.Trigger)).ToHashSet();

        CategoryMatch? category = null;
        var expansions = new List<string>();
        foreach (var rule in vocabulary.Rules.Synonyms)
        {
            var trigger = fired.FirstOrDefault(m => m.Rule == rule).Trigger;
            if (trigger is null) continue;

            if (rule.CategoryName is not null && category is null)
            {
                category = vocabulary.FindByName(rule.CategoryName);
                if (category is not null) reasons.Add($"synonym \"{trigger}\" -> {rule.CategoryName}");
            }
            if (rule.Expansion is not null && !expansions.Contains(rule.Expansion))
            {
                expansions.Add(rule.Expansion);
                reasons.Add($"synonym \"{trigger}\" adds \"{rule.Expansion}\"");
            }
        }
        return (category, expansions, triggerWords, fired.Where(m => m.Rule.Expansion is not null).Select(m => m.Trigger));
    }

    /// <summary>
    /// "jdg ngon" -> "junmai daiginjo ngon", before anything else, so that diacritics, categories and the keyword
    /// search all see the full words. Whole words only ("jdgx" stays), and never a word some product name uses:
    /// there it is a name, not a short form.
    /// </summary>
    private static string ExpandAbbreviations(string text, CatalogVocabulary vocabulary, List<string> reasons)
    {
        var abbreviations = vocabulary.Rules.Abbreviations;
        if (abbreviations.Count == 0) return text;

        return WordPattern().Replace(text, match =>
        {
            var folded = VietnameseText.Fold(match.Value);
            if (!abbreviations.TryGetValue(folded, out var full) || vocabulary.IsNameWord(folded)) return match.Value;
            reasons.Add($"abbreviation \"{match.Value}\" -> \"{full}\"");
            return full;
        });
    }

    private static string WithoutFillerWords(string restored, IReadOnlySet<string> fillerWords)
    {
        var words = VietnameseText.Words(restored);
        var kept = words.Where(w => !fillerWords.Contains(w)).ToList();
        return kept.Count > 0 ? string.Join(" ", kept) : restored; // a query made only of filler stays as typed
    }

    /// <summary>The text without the given folded words; empty when nothing is left.</summary>
    private static string Without(string text, IReadOnlySet<string> foldedWords) =>
        foldedWords.Count == 0
            ? text
            : string.Join(" ", VietnameseText.Words(text).Where(w => !foldedWords.Contains(VietnameseText.Fold(w))));

    private static string Padded(IEnumerable<string> words) => $" {string.Join(" ", words)} ";

    private static string Join(string text, List<string> expansions) =>
        expansions.Count == 0 ? text : $"{text} {string.Join(" ", expansions)}";

    // e.g. SK-OZA-041. The last group must contain a digit, otherwise brand names such as
    // "kiku-masamune" would be treated as codes and lose the meaning-based search.
    [GeneratedRegex(@"^(?:sk-[a-z0-9]+(?:-[a-z0-9]+)*|sk [a-z0-9]+ [0-9]+|[a-z]{2,}(?:-[a-z0-9]+)*-[a-z]*[0-9][a-z0-9]*)$")]
    private static partial Regex SkuPattern();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordPattern();
}
