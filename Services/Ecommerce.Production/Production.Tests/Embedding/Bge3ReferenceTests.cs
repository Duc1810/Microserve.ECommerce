using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Production.Application.Commons.Options;
using Production.Infrastructure.Services.Embedding;
using Xunit;
using Xunit.Abstractions;

namespace Production.Tests.Embedding;

/// <summary>
/// Compares the C# pipeline with TestData/bge-m3-reference.json, produced by the Hugging Face
/// tokenizer and the same ONNX file. Needs models/bge-m3 (scripts/download-model.ps1).
/// </summary>
public class Bge3ReferenceTests : IClassFixture<Bge3ReferenceTests.Fixture>
{
    private readonly Fixture _fx;
    private readonly ITestOutputHelper _output;

    public Bge3ReferenceTests(Fixture fx, ITestOutputHelper output)
    {
        _fx = fx;
        _output = output;
    }

    public static IEnumerable<object[]> Cases() =>
        Enumerable.Range(0, Fixture.LoadReference().Items.Count).Select(i => new object[] { i });

    [Theory]
    [MemberData(nameof(Cases))]
    public void Token_ids_match_huggingface_tokenizer(int index)
    {
        var item = _fx.Reference.Items[index];

        var ids = _fx.Tokenizer.Encode(item.Text, _fx.Reference.MaxTokens);

        Assert.True(item.InputIds.SequenceEqual(ids),
            $"'{item.Text}'\n expected [{string.Join(",", item.InputIds)}]\n actual   [{string.Join(",", ids)}]");
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Vector_matches_reference(int index)
    {
        var item = _fx.Reference.Items[index];

        var vector = _fx.Service.Embed(item.Text);

        Assert.Equal(1024, vector.Length);
        var cosine = vector.Zip(item.Vector, (a, b) => (double)a * b).Sum();
        _output.WriteLine($"cosine {cosine:F6}  '{item.Text}'");
        Assert.True(cosine >= 0.99, $"cosine {cosine:F6} for '{item.Text}'");
    }

    [Fact]
    public void Vector_is_unit_length()
    {
        var vector = _fx.Service.Embed("rượu vang đỏ Pháp");

        var norm = Math.Sqrt(vector.Sum(x => (double)x * x));
        Assert.InRange(norm, 0.9999, 1.0001);
    }

    public sealed class Fixture : IDisposable
    {
        public Reference Reference { get; } = LoadReference();
        public Bge3Tokenizer Tokenizer { get; }
        public OnnxEmbeddingService Service { get; }

        public Fixture()
        {
            var dir = FindModelDir();
            var options = new EmbeddingOptions
            {
                ModelPath = Path.Combine(dir, "model_int8.onnx"),
                TokenizerPath = Path.Combine(dir, "sentencepiece.bpe.model"),
                MaxTokens = Reference.MaxTokens,
            };
            Tokenizer = new Bge3Tokenizer(options.TokenizerPath);
            Service = new OnnxEmbeddingService(Options.Create(options), NullLogger<OnnxEmbeddingService>.Instance);
        }

        public static Reference LoadReference()
        {
            var path = Path.Combine(AppContext.BaseDirectory, "TestData", "bge-m3-reference.json");
            return JsonSerializer.Deserialize<Reference>(File.ReadAllText(path),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        }

        // walks up from bin/ to the service folder that holds models/bge-m3
        private static string FindModelDir()
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            {
                var candidate = Path.Combine(d.FullName, "models", "bge-m3");
                if (File.Exists(Path.Combine(candidate, "model_int8.onnx"))) return candidate;
            }
            throw new InvalidOperationException("models/bge-m3 not found; run scripts/download-model.ps1");
        }

        public void Dispose() => Service.Dispose();
    }

    public sealed record Reference(int MaxTokens, List<ReferenceItem> Items);
    public sealed record ReferenceItem(string Text, long[] InputIds, float[] Vector);
}
