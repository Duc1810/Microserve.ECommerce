using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Production.Application.Commons.Interfaces;
using Production.Application.Commons.Options;

namespace Production.Infrastructure.Services.Embedding;

/// <summary>
/// bge-reranker-v2-m3 computed in-process: every (query, document) pair in one batch -> one logit each -> sigmoid.
/// Register as a singleton: the model is loaded once and InferenceSession.Run is thread-safe.
/// A failure or a timeout returns no scores, and the search keeps its fused order.
/// </summary>
public sealed class OnnxReranker : IReranker, IDisposable
{
    private const long Pad = 1; // <pad> in the XLM-R vocabulary

    private readonly InferenceSession _session;
    private readonly Bge3Tokenizer _tokenizer;
    private readonly RerankOptions _options;
    private readonly ILogger<OnnxReranker> _logger;

    public OnnxReranker(IOptions<RerankOptions> options, ILogger<OnnxReranker> logger)
    {
        _options = options.Value;
        _logger = logger;

        // fail at startup, not on the first search
        foreach (var path in new[] { _options.ModelPath, _options.TokenizerPath })
            if (!File.Exists(path))
                throw new FileNotFoundException(
                    $"Reranker file not found: {Path.GetFullPath(path)}. Run scripts/download-model.ps1.", path);

        _session = new InferenceSession(_options.ModelPath, new SessionOptions
        {
            IntraOpNumThreads = _options.IntraOpThreads,
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
        });
        _tokenizer = new Bge3Tokenizer(_options.TokenizerPath);
    }

    public async Task<IReadOnlyList<float>> ScoreAsync(string query, IReadOnlyList<string> documents, CancellationToken cancellationToken = default)
    {
        if (documents.Count == 0) return Array.Empty<float>();

        // disposed by the batch itself once ONNX has returned, never while it still runs
        var run = new RunOptions();
        var finished = false;
        var batch = Task.Run(() =>
        {
            try { return Score(query, documents, run); }
            finally
            {
                lock (run)
                {
                    finished = true;
                    run.Dispose();
                }
            }
        }, cancellationToken);
        try
        {
            // ONNX runs synchronously; waiting with a timeout keeps a slow batch from slowing the answer
            return await batch.WaitAsync(TimeSpan.FromMilliseconds(_options.TimeoutMs), cancellationToken);
        }
        catch (TimeoutException)
        {
            // stop the abandoned batch, otherwise it keeps the CPU busy and slows the searches that follow
            lock (run)
                if (!finished) run.Terminate = true;
            // a terminated run throws; nobody awaits it any more, so its error is observed here
            _ = batch.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            _logger.LogWarning("Reranking {Count} candidates took over {TimeoutMs} ms, keeping the fused order", documents.Count, _options.TimeoutMs);
            return Array.Empty<float>();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Reranking failed, keeping the fused order");
            return Array.Empty<float>();
        }
    }

    private float[] Score(string query, IReadOnlyList<string> documents, RunOptions run)
    {
        var pairs = documents.Select(d => _tokenizer.EncodePair(query, d, _options.MaxTokens)).ToList();
        var length = pairs.Max(p => p.Length);

        var ids = new long[pairs.Count * length];
        var mask = new long[pairs.Count * length];
        Array.Fill(ids, Pad);
        for (var row = 0; row < pairs.Count; row++)
            for (var col = 0; col < pairs[row].Length; col++)
            {
                ids[row * length + col] = pairs[row][col];
                mask[row * length + col] = 1;
            }

        var shape = new[] { pairs.Count, length };
        using var results = _session.Run(new[]
        {
            NamedOnnxValue.CreateFromTensor("input_ids", new DenseTensor<long>(ids, shape)),
            NamedOnnxValue.CreateFromTensor("attention_mask", new DenseTensor<long>(mask, shape)),
        }, _session.OutputMetadata.Keys.ToList(), run);

        var logits = results[0].AsTensor<float>(); // [pairs, 1]
        return Enumerable.Range(0, pairs.Count).Select(i => 1f / (1f + MathF.Exp(-logits[i, 0]))).ToArray();
    }

    public void Dispose() => _session.Dispose();
}

/// <summary>Used while reranking is switched off: no model is loaded and the fused order is kept.</summary>
public sealed class NoReranker : IReranker
{
    public Task<IReadOnlyList<float>> ScoreAsync(string query, IReadOnlyList<string> documents, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<float>>(Array.Empty<float>());
}
