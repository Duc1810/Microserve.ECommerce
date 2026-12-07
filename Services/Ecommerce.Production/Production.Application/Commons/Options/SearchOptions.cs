namespace Production.Application.Commons.Options;

public class SearchOptions
{
    /// <summary>Alias the application reads and writes. Reindexing means moving this alias.</summary>
    public string IndexAlias { get; set; } = "products-search";

    /// <summary>Physical index behind the alias. Bump it when the mapping or the embedding model changes: startup creates it and moves the alias.</summary>
    public string IndexName { get; set; } = "products-v5";

    /// <summary>Minimum raw cosine similarity for a vector hit (-1..1). Null disables the cut-off.</summary>
    public float? MinSimilarity { get; set; }

    /// <summary>At most this many products are shown; only products that really match the query count.</summary>
    public int MaxResults { get; set; } = 5;

    /// <summary>Top-k taken from each retriever (BM25, kNN) before RRF fusion.</summary>
    public int CandidatesPerMethod { get; set; } = 20;

    /// <summary>HNSW candidates the kNN search examines per shard to find its top-k (higher = better recall, slower).</summary>
    public int KnnNumCandidates { get; set; } = 100;

    // Fusion weights are decided per query by QueryAnalyzer (SearchWeights), not configured globally.
}
