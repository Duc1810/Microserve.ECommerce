namespace Production.Application.Search;

/// <param name="SearchableText">Everything else a shopper may match (tags, attributes, descriptions); only used to count how common a word is.</param>
public sealed record CatalogProduct(Guid Id, string NameVi, string? NameEn, IReadOnlyList<string> LegacyCategories, string? SearchableText = null);

/// <param name="IsGroup">True when other categories have this one as parent, i.e. a menu group such as "Rượu vang".</param>
/// <param name="IsTag">A product tag such as "Sake đạt giải thưởng"; searched exactly like a leaf category.</param>
public sealed record CatalogCategory(int Id, string NameVi, string? NameEn, IReadOnlyCollection<Guid> ProductIds,
    bool IsGroup = false, bool IsTag = false);

public sealed record CategoryMatch(int Id, string Name, IReadOnlyCollection<Guid> ProductIds, bool IsTag = false);

/// <summary>
/// Immutable snapshot of the catalog words the query analyzer needs. Built only from catalog data,
/// never from evaluation queries, so gains measured on held-out queries are real.
/// </summary>
public sealed class CatalogVocabulary
{
    private const double DistinctiveShare = 0.2; // a word in at least 20% of names cannot identify a product
    private const int MaxPins = 3;               // matching more products than this is a search, not a name
    private const int CategoryNameWeight = 3;    // category names are curated, product names are noisy

    private readonly Dictionary<string, string> _unigram;
    private readonly Dictionary<(string, string), (string, string)> _bigram;
    private readonly string[][] _rulePairs;
    private readonly HashSet<string> _singleLabels;
    private readonly List<(Guid Id, HashSet<string> Tokens)> _names;
    private readonly Dictionary<string, int> _nameDf;
    private readonly List<(string Phrase, CategoryMatch Category)> _categoryPhrases;
    private readonly Dictionary<string, int> _termDf; // in how many products (any field) a folded word appears
    private readonly List<string> _productTexts;      // folded words of each product, space padded, for phrase counts

    /// <summary>Synonym, abbreviation and filler rules, refreshed together with the catalog words they point at.</summary>
    public SearchRules Rules { get; }

    /// <summary>Category rules dropped because the catalog has no category or tag of that name.</summary>
    public IReadOnlyList<string> SkippedRuleTargets { get; }

    public static CatalogVocabulary Empty { get; } = Build(Array.Empty<CatalogProduct>(), Array.Empty<CatalogCategory>());

    public int ProductCount => _names.Count;

    private CatalogVocabulary(
        Dictionary<string, string> unigram,
        Dictionary<(string, string), (string, string)> bigram,
        List<(Guid, HashSet<string>)> names,
        Dictionary<string, int> nameDf,
        List<(string, CategoryMatch)> categoryPhrases,
        Dictionary<string, int> termDf,
        List<string> productTexts,
        SearchRules rules,
        IReadOnlyList<string> skippedRuleTargets)
    {
        Rules = rules;
        _rulePairs = rules.Synonyms.SelectMany(rule => rule.Triggers).Distinct()
            .Select(trigger => VietnameseText.Words(trigger).ToArray()).Where(words => words.Length == 2).ToArray();
        _singleLabels = categoryPhrases.Select(entry => entry.Item1).Concat(rules.ProductLines.Select(line => line.Word))
            .Where(label => label.Length >= 4 && !label.Contains(' ')).ToHashSet();
        SkippedRuleTargets = skippedRuleTargets;
        _unigram = unigram;
        _bigram = bigram;
        _names = names;
        _nameDf = nameDf;
        _categoryPhrases = categoryPhrases;
        _termDf = termDf;
        _productTexts = productTexts;

    }

    /// <param name="rules">Rules read from the SearchSynonyms table; <see cref="SearchRules.Default"/> when omitted.</param>
    public static CatalogVocabulary Build(
        IReadOnlyCollection<CatalogProduct> products, IReadOnlyCollection<CatalogCategory> categories, SearchRules? rules = null)
    {
        // Diacritics are learnt from names only: descriptions taught "sake co ga" -> "sake có gà".
        var texts = products.Select(p => (p.NameVi, 1))
            .Concat(products.Select(p => (string.Join(" ", p.LegacyCategories), 1)))
            .Concat(categories.Select(c => (c.NameVi, CategoryNameWeight)));
        var (unigram, bigram) = LearnDiacritics(texts);

        var names = products
            .Select(p => (p.Id, VietnameseText.Tokens($"{p.NameVi} {p.NameEn}").ToHashSet()))
            .ToList();
        var nameDf = names.SelectMany(n => n.Item2).GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());

        var phrases = new List<(string, CategoryMatch)>();
        // Menu groups ("Rượu vang" = every wine) do not narrow anything: "white wine from France"
        // matched "wine" and pushed red wines up. Only leaf categories become query categories.
        foreach (var c in categories.Where(c => !c.IsGroup))
        {
            var match = new CategoryMatch(c.Id, c.NameVi, c.ProductIds, c.IsTag);
            foreach (var label in new[] { c.NameVi, c.NameEn }.Where(l => !string.IsNullOrWhiteSpace(l)))
                foreach (var phrase in PhrasesOf(label!))
                    phrases.Add((phrase, match));
        }

        // Shoppers drop words from names: "red wine" for "French Red Wine", "hằng ngày" for "Uống hằng ngày".
        // A run of two or more words inside a name also identifies the category, but only when no other
        // category name contains it ("junmai ginjo" sits in several and is skipped).
        var full = phrases.Select(p => p.Item1).ToHashSet();
        var filler = (rules ?? SearchRules.Default).FillerWords.Select(VietnameseText.Fold).ToHashSet();
        var subPhrases = phrases
            .SelectMany(p => SubPhrases(p.Item1).Select(s => (Sub: s, p.Item2)))
            .Where(x => !full.Contains(x.Sub) && !filler.Contains(x.Sub.Split(' ')[0]))
            .GroupBy(x => x.Sub)
            .Where(g => g.Select(x => x.Item2.Id).Distinct().Count() == 1)
            .Select(g => (g.Key, g.First().Item2))
            .ToList();
        phrases.AddRange(subPhrases);

        var productTokens = products
            .Select(p => VietnameseText.Tokens($"{p.NameVi} {p.NameEn} {string.Join(" ", p.LegacyCategories)} {p.SearchableText}"))
            .ToList();
        var termDf = productTokens
            .SelectMany(t => t.Distinct())
            .GroupBy(t => t)
            .ToDictionary(g => g.Key, g => g.Count());
        var productTexts = productTokens.Select(t => $" {string.Join(" ", t)} ").ToList();

        // a rule pointing at a renamed or deleted category must not break the others
        var categoryNames = phrases.Select(p => p.Item2.Name).ToHashSet();
        var checkedRules = (rules ?? SearchRules.Default).WithoutUnknownCategories(categoryNames.Contains, out var skipped);

        return new CatalogVocabulary(unigram, bigram, names, nameDf, phrases, termDf, productTexts, checkedRules, skipped);
    }

    /// <summary>
    /// The query words that can tell products apart: known to the catalog and present in fewer than 20% of products.
    /// An unknown word of six or more letters is corrected when exactly one edit away from a known word ("mester" -> "master"),
    /// the same tolerance the keyword search uses; shorter unknown words are dropped because they cannot be checked.
    /// </summary>
    /// <param name="phrases">Multi-word terms checked as a whole, e.g. a synonym expansion: "hải sản" is rare,
    /// while "hải" and "sản" alone are common and could never gate anything.</param>
    public IReadOnlyList<string> KeyTerms(string text, IEnumerable<string>? phrases = null)
    {
        var limit = DistinctiveShare * _names.Count;
        var result = new List<string>();
        foreach (var phrase in (phrases ?? Enumerable.Empty<string>()).Select(p => string.Join(" ", VietnameseText.Tokens(p))))
        {
            var df = phrase.Contains(' ') ? _productTexts.Count(t => t.Contains($" {phrase} ", StringComparison.Ordinal))
                : _termDf.GetValueOrDefault(phrase);
            if (df > 0 && df < limit && !result.Contains(phrase)) result.Add(phrase);
        }
        foreach (var token in VietnameseText.Tokens(text).Distinct())
        {
            // "4" or "15" are scores, temperatures, percentages: they never identify a product. Years ("2024")
            // and codes stay; numbers inside a product name are handled by name pinning.
            if (token.Length <= 2 && token.All(char.IsDigit)) continue;
            var term = _termDf.ContainsKey(token) ? token : token.Length >= 6 ? CorrectTypo(token) : null;
            if (term is not null && _termDf[term] < limit && !result.Contains(term))
                result.Add(term);
        }
        return result;
    }

    /// <summary>
    /// Words of three or more letters the catalog has never seen and that are no typo of a known word
    /// ("heineken" in a wine shop). When nothing else matches, they mean the shop does not sell it.
    /// </summary>
    /// <summary>
    /// The product lines the shopper chose ("sake", "rượu vang"), as the folded word every result must contain.
    /// Explicit rules, not guessed from word counts: "hương" or "hằng ngày" are as common as "sake" and also
    /// appear in category names, yet they choose nothing.
    /// </summary>
    public IReadOnlyList<string> LineTerms(string text)
    {
        var padded = $" {string.Join(" ", VietnameseText.Tokens(text))} ";
        return Rules.ProductLines
            .Where(line => line.Triggers.Any(t => padded.Contains($" {string.Join(" ", VietnameseText.Tokens(t))} ", StringComparison.Ordinal)))
            .Select(line => line.Word)
            .Distinct()
            .ToList();
    }

    public IReadOnlyList<string> UnknownTerms(string text) =>
        VietnameseText.Tokens(text)
            .Distinct()
            .Where(t => t.Length >= 3 && !_termDf.ContainsKey(t) && (t.Length < 6 || CorrectTypo(t) is null))
            .ToList();

    private string? CorrectTypo(string token) =>
        _termDf.Keys
            .Where(k => Math.Abs(k.Length - token.Length) <= 1 && WithinOneEdit(k, token))
            .OrderByDescending(k => _termDf[k]) // several candidates: the most common reading
            .ThenBy(k => k, StringComparer.Ordinal)
            .FirstOrDefault();

    private static bool WithinOneEdit(string a, string b)
    {
        if (a.Length > b.Length) (a, b) = (b, a);
        int i = 0, j = 0, edits = 0;
        while (i < a.Length && j < b.Length)
        {
            if (a[i] == b[j]) { i++; j++; continue; }
            if (++edits > 1) return false;
            if (a.Length == b.Length) i++; // substitution
            j++;                           // insertion into the shorter word
        }
        return edits + (b.Length - j) + (a.Length - i) <= 1;
    }

    /// <summary>"ruou vang do" -> "rượu vang đỏ". A word pair decides ambiguous syllables before single words do.</summary>
    public string Restore(string text)
    {
        var accented = VietnameseText.HasDiacritics(text);

        var words = VietnameseText.Words(text);
        var output = words.ToArray();
        var fixedByPair = new bool[words.Count];
        for (var i = 0; i < words.Count - 1; i++)
        {
            if (!accented && _bigram.TryGetValue((words[i], words[i + 1]), out var pair))
            {
                (output[i], output[i + 1]) = pair;
                fixedByPair[i] = fixedByPair[i + 1] = true;
            }
        }
        for (var i = 0; i < words.Count; i++)
            if (!accented && !fixedByPair[i] && _unigram.TryGetValue(words[i], out var word))
                output[i] = word;

        // Repair a short syllable only when its neighbour identifies one curated phrase.
        for (var i = 0; i + 1 < words.Count; i++)
        {
            var left = words[i];
            var right = words[i + 1];
            var candidates = _rulePairs.Where(pair =>
                (SameReading(left, pair[0]) && Near(right, pair[1])) ||
                (SameReading(right, pair[1]) && Near(left, pair[0]))).Take(2).ToList();
            if (candidates.Count == 1)
            {
                output[i] = candidates[0][0];
                output[i + 1] = candidates[0][1];
            }
        }
        for (var i = 0; i < words.Count; i++)
        {
            var token = VietnameseText.Fold(words[i]);
            if (token.Length < 5 || _termDf.ContainsKey(token) || VietnameseText.HasDiacritics(words[i])) continue;
            var labels = _singleLabels.Where(label => WithinOneEdit(token, label)).Take(2).ToList();
            if (labels.Count == 1) output[i] = labels[0];
        }
        return output.SequenceEqual(words) ? text : string.Join(" ", output);
    }

    private static bool SameReading(string typed, string canonical) =>
        typed == canonical || (!VietnameseText.HasDiacritics(typed) && typed == VietnameseText.Fold(canonical));

    private bool Near(string typed, string canonical)
    {
        var token = VietnameseText.Fold(typed);
        var target = VietnameseText.Fold(canonical);
        if (token == target) return SameReading(typed, canonical);
        return token.Length >= 3 && target.Length >= 3 && !IsNameWord(token) && WithinOneEdit(token, target);
    }

    /// <summary>Products whose name contains every distinctive word of the query, when that is at most three.</summary>
    public IReadOnlyList<Guid> PinByName(string text)
    {
        if (_names.Count == 0) return Array.Empty<Guid>();

        var distinctive = VietnameseText.Tokens(text)
            .Where(t => _nameDf.GetValueOrDefault(t) < DistinctiveShare * _names.Count)
            .Distinct()
            .ToList();
        if (distinctive.Count == 0) return Array.Empty<Guid>();

        var hits = _names.Where(n => distinctive.All(n.Tokens.Contains)).Select(n => n.Id).ToList();
        return hits.Count <= MaxPins ? hits : Array.Empty<Guid>();
    }

    /// <summary>The category whose name appears as a whole phrase in the query; the longest phrase wins.</summary>
    public CategoryMatch? MatchCategory(string text)
    {
        var padded = $" {PhraseKey(text)} ";
        return _categoryPhrases
            .Where(p => padded.Contains($" {p.Phrase} ", StringComparison.Ordinal))
            .OrderByDescending(p => p.Phrase.Length)
            .ThenBy(p => p.Category.ProductIds.Count) // same length: the more specific category
            .ThenBy(p => p.Category.Id)
            .Select(p => p.Category)
            .FirstOrDefault();
    }

    /// <summary>True when the folded word appears in some product name, e.g. a short form that is really a brand.</summary>
    public bool IsNameWord(string foldedWord) => _nameDf.ContainsKey(foldedWord);

    /// <summary>A leaf category or tag by its exact Vietnamese name, e.g. the target of a synonym rule.</summary>
    public CategoryMatch? FindByName(string nameVi) =>
        _categoryPhrases.Select(p => p.Category).FirstOrDefault(c => c.Name == nameVi);

    // "&", "và" and "and" join two halves of a name; dropping them lets "hoa quả và thơm nồng"
    // match "Hương hoa quả & Thơm nồng" ("&" is not even a token)
    private static readonly HashSet<string> Conjunctions = new() { "va", "and" };

    private static string PhraseKey(string text) =>
        string.Join(" ", VietnameseText.Tokens(text).Where(t => !Conjunctions.Contains(t)));

    private static IEnumerable<string> SubPhrases(string phrase)
    {
        var words = phrase.Split(' ');
        for (var length = 2; length < words.Length; length++)
            for (var start = 0; start + length <= words.Length; start++)
                yield return string.Join(" ", words.Skip(start).Take(length));
    }

    private static IEnumerable<string> PhrasesOf(string label)
    {
        // "Nigori (sake đục)" -> "nigori sake duc", "nigori", "sake duc"
        var parts = new[] { label }.Concat(label.Split('(', ')', '/'));
        return parts
            .Select(PhraseKey)
            .Where(p => p.Length >= 3)
            .Distinct();
    }

    private static (Dictionary<string, string>, Dictionary<(string, string), (string, string)>) LearnDiacritics(
        IEnumerable<(string Text, int Weight)> texts)
    {
        var unigram = new Dictionary<string, Dictionary<string, int>>();
        var bigram = new Dictionary<(string, string), Dictionary<(string, string), int>>();

        foreach (var (text, weight) in texts)
        {
            var words = VietnameseText.Words(text);
            for (var i = 0; i < words.Count; i++)
            {
                Count(unigram, VietnameseText.Fold(words[i]), words[i], weight);
                if (i + 1 < words.Count)
                    Count(bigram, (VietnameseText.Fold(words[i]), VietnameseText.Fold(words[i + 1])), (words[i], words[i + 1]), weight);
            }
        }

        return (unigram.ToDictionary(e => e.Key, e => Best(e.Value)), bigram.ToDictionary(e => e.Key, e => Best(e.Value)));
    }

    private static void Count<TKey, TValue>(Dictionary<TKey, Dictionary<TValue, int>> table, TKey key, TValue value, int weight)
        where TKey : notnull where TValue : notnull
    {
        if (!table.TryGetValue(key, out var counts)) table[key] = counts = new Dictionary<TValue, int>();
        counts[value] = counts.GetValueOrDefault(value) + weight;
    }

    // highest count; on a tie the form seen first, so the result does not depend on hash order
    private static T Best<T>(Dictionary<T, int> counts) where T : notnull =>
        counts.Aggregate((best, next) => next.Value > best.Value ? next : best).Key;
}
