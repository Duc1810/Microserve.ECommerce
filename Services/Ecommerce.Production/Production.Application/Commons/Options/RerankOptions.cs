namespace Production.Application.Commons.Options;

/// <summary>Cross-encoder reranking of the fused candidates (bge-reranker-v2-m3). Off unless measured to help.</summary>
public class RerankOptions
{
    public bool Enabled { get; set; }
    public string ModelPath { get; set; } = "models/bge-reranker-v2-m3/model_int8.onnx";
    /// <summary>Same sentencepiece model as bge-m3: the reranker is built on it.</summary>
    public string TokenizerPath { get; set; } = "models/bge-m3/sentencepiece.bpe.model";
    /// <summary>Query and document together are cut to this many tokens.</summary>
    public int MaxTokens { get; set; } = 384;
    /// <summary>How many of the best fused candidates are reranked.</summary>
    public int Candidates { get; set; } = 20;
    /// <summary>Share of the final score taken from the reranker; the rest stays with the fused rank.</summary>
    public double Weight { get; set; } = 0.7;
    /// <summary>Past this, the fused order is kept and the search answers without waiting.</summary>
    public int TimeoutMs { get; set; } = 250;
    public int IntraOpThreads { get; set; } = 2;
}
