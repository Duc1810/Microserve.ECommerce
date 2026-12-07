namespace Production.Application.Commons.Options;

public class EmbeddingOptions
{
    public string ModelPath { get; set; } = "models/bge-m3/model_int8.onnx";
    public string TokenizerPath { get; set; } = "models/bge-m3/sentencepiece.bpe.model";
    public int MaxTokens { get; set; } = 512;
    /// <summary>Caps the CPU threads one embedding call may use, so it cannot starve API requests.</summary>
    public int IntraOpThreads { get; set; } = 2;
    /// <summary>Query vectors kept in memory (one is 4 KB). 0 disables the cache.</summary>
    public int QueryCacheSize { get; set; } = 1000;
    /// <summary>How long a cached query vector lives; vectors only change when the model does.</summary>
    public int QueryCacheMinutes { get; set; } = 60;
}
