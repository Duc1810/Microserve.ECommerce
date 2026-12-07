namespace Production.Application.Search;

public enum QueryType { Sku, Category, Name, Free }

/// <summary>Weights of each ranked list in the weighted RRF fusion. Zero means the list is not used.</summary>
public sealed record SearchWeights(double Lexical, double Vector, double Category)
{
    public static readonly SearchWeights LexicalOnly = new(1, 0, 0);
    // keywords and the category decide, meaning only nudges (measured: search-eval L8)
    public static readonly SearchWeights CategoryQuery = new(3, 0.5, 3);
    public static readonly SearchWeights Default = new(3, 1, 0);
}

/// <summary>What the query analyzer decided. Search layers execute it; they do not decide again.</summary>
/// <param name="LexicalText">Sent to BM25: restored text without filler words, plus synonym expansions.</param>
/// <param name="VectorText">Embedded: restored text plus synonym expansions.</param>
/// <param name="CategoryId">Set for a category; null for a tag (tags and categories have separate id ranges).</param>
/// <param name="KeyTerms">Query words rare enough to tell products apart (folded). Empty: no word can gate results.</param>
/// <param name="MinKeyTermMatches">How many key terms a product must contain to count as a real match.</param>
/// <param name="UnknownTerms">Words the catalog never uses ("heineken"); with nothing else matching, the shop does not sell it.</param>
/// <param name="PreferEnglish">The shopper reads English (lang=en): English names weigh more and are shown.</param>
/// <param name="LineTerms">Product-line words ("sake", "vang") every result must contain; ignored when none would.</param>
/// <param name="Filter">Limits written as words ("dưới 13 độ"); limits passed explicitly to the API take precedence.</param>
public sealed record QueryPlan(
    QueryType Type,
    string Text,
    string RestoredText,
    string LexicalText,
    string VectorText,
    IReadOnlyList<Guid> PinnedIds,
    int? CategoryId,
    string? CategoryName,
    IReadOnlyCollection<Guid> CategoryProductIds,
    SearchWeights Weights,
    IReadOnlyList<string> Reasons,
    IReadOnlyList<string> KeyTerms,
    int MinKeyTermMatches,
    IReadOnlyList<string> UnknownTerms,
    QueryFilter? Filter = null,
    IReadOnlyList<string>? LineTerms = null,
    bool PreferEnglish = false,
    IReadOnlyList<string>? EvidencePhrases = null);
