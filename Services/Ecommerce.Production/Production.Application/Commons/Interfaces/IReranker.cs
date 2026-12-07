namespace Production.Application.Commons.Interfaces;

/// <summary>
/// Scores how well each document answers the query by reading both together (cross-encoder).
/// Slower than comparing vectors, so it only reorders the few candidates fusion already found.
/// </summary>
public interface IReranker
{
    /// <returns>One relevance score in 0..1 per document, in the given order; empty when reranking is off or failed.</returns>
    Task<IReadOnlyList<float>> ScoreAsync(string query, IReadOnlyList<string> documents, CancellationToken cancellationToken = default);
}
