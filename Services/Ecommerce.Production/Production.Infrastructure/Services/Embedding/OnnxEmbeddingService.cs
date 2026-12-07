using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Production.Application.Commons.Interfaces;
using Production.Application.Commons.Options;

namespace Production.Infrastructure.Services.Embedding;

/// <summary>
/// bge-m3 dense embeddings computed in-process: tokens -> ONNX model -> first token (CLS) -> L2 normalize.
/// Register as a singleton: the model is loaded once and InferenceSession.Run is thread-safe.
/// </summary>
public sealed class OnnxEmbeddingService : IEmbeddingService, IDisposable
{
    private const int Dims = 1024;

    private readonly InferenceSession _session;
    private readonly Bge3Tokenizer _tokenizer;
    private readonly int _maxTokens;
    private readonly ILogger<OnnxEmbeddingService> _logger;

    public OnnxEmbeddingService(IOptions<EmbeddingOptions> options, ILogger<OnnxEmbeddingService> logger)
    {
        var o = options.Value;
        _logger = logger;
        _maxTokens = o.MaxTokens;

        // fail at startup, not on the first search
        foreach (var path in new[] { o.ModelPath, o.TokenizerPath })
            if (!File.Exists(path))
                throw new FileNotFoundException(
                    $"Embedding file not found: {Path.GetFullPath(path)}. Run scripts/download-model.ps1.", path);

        var sessionOptions = new SessionOptions
        {
            IntraOpNumThreads = o.IntraOpThreads,
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
        };
        _session = new InferenceSession(o.ModelPath, sessionOptions);

        var inputs = _session.InputMetadata.Keys;
        if (!inputs.Contains("input_ids") || !inputs.Contains("attention_mask"))
            throw new InvalidOperationException(
                $"Unexpected model inputs [{string.Join(", ", inputs)}]; expected input_ids and attention_mask.");

        _tokenizer = new Bge3Tokenizer(o.TokenizerPath);
    }

    public int Dimensions => Dims;

    // bge-m3 uses no query/document prefixes
    public Task<float[]> GetDocumentVectorAsync(string text, CancellationToken cancellationToken = default)
        => Task.FromResult(SafeEmbed(text));

    public Task<float[]> GetQueryVectorAsync(string text, CancellationToken cancellationToken = default)
        => Task.FromResult(SafeEmbed(text));

    public Task<bool> IsHealthyAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);

    private float[] SafeEmbed(string text)
    {
        try
        {
            return Embed(text);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ONNX embedding failed");
            return Array.Empty<float>();
        }
    }

    public float[] Embed(string text)
    {
        var ids = _tokenizer.Encode(text, _maxTokens);
        var shape = new[] { 1, ids.Length };
        var mask = new long[ids.Length];
        Array.Fill(mask, 1L);

        using var results = _session.Run(new[]
        {
            NamedOnnxValue.CreateFromTensor("input_ids", new DenseTensor<long>(ids, shape)),
            NamedOnnxValue.CreateFromTensor("attention_mask", new DenseTensor<long>(mask, shape)),
        });

        var hidden = results[0].AsTensor<float>(); // [1, tokens, 1024]
        var vector = new float[Dims];
        for (var i = 0; i < Dims; i++) vector[i] = hidden[0, 0, i];

        var norm = MathF.Sqrt(vector.Sum(x => x * x));
        for (var i = 0; i < Dims; i++) vector[i] /= norm;
        return vector;
    }

    public void Dispose() => _session.Dispose();
}
