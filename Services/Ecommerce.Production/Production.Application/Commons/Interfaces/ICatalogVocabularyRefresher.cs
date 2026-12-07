namespace Production.Application.Commons.Interfaces;

/// <summary>Rebuilds what the query analyzer knows (catalog words and search rules) from the database.</summary>
public interface ICatalogVocabularyRefresher
{
    Task<CatalogVocabularyStats> RefreshAsync(CancellationToken cancellationToken = default);
}

public sealed record CatalogVocabularyStats(int Products, int Categories, int Tags, int Rules, IReadOnlyList<string> SkippedRuleTargets);
