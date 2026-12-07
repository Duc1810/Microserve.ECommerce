namespace Production.Application.Search;

/// <summary>One retriever's ranked candidates (best first) and how much its ranks count.</summary>
public sealed record RankedList(string Source, IReadOnlyList<Guid> Ids, double Weight);

public sealed record FusedCandidate(double Score, IReadOnlyCollection<string> MatchedBy);

/// <summary>
/// Weighted Reciprocal Rank Fusion: score = Σ weight / (k + rank), rank starting at 1.
/// Ranks only, because BM25 scores and cosine similarities are on different scales.
/// </summary>
public static class RankFusion
{
    public const int RankConstant = 60;

    public static Dictionary<Guid, FusedCandidate> Fuse(IEnumerable<RankedList> lists)
    {
        var scores = new Dictionary<Guid, double>();
        var sources = new Dictionary<Guid, List<string>>();
        foreach (var list in lists)
        {
            for (var rank = 0; rank < list.Ids.Count; rank++)
            {
                var id = list.Ids[rank];
                if (!sources.TryGetValue(id, out var found)) sources[id] = found = new List<string>();
                if (!found.Contains(list.Source)) found.Add(list.Source);
                // a zero-weight list still records where a product came from, but adds nothing to its score
                if (list.Weight > 0) scores[id] = scores.GetValueOrDefault(id) + list.Weight / (RankConstant + rank + 1);
            }
        }
        return sources.ToDictionary(x => x.Key, x => new FusedCandidate(scores.GetValueOrDefault(x.Key), x.Value));
    }
}
