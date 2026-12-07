using Microsoft.ML.Tokenizers;

namespace Production.Infrastructure.Services.Embedding;

/// <summary>
/// Turns text into the token ids bge-m3 expects (XLM-RoBERTa vocabulary).
/// Checked against ids produced by the Hugging Face tokenizer in Production.Tests.
/// </summary>
public sealed class Bge3Tokenizer
{
    private const long Bos = 0; // <s>
    private const long Eos = 2; // </s>
    private const long Unk = 3; // <unk>

    private readonly SentencePieceTokenizer _spm;

    public Bge3Tokenizer(string sentencePieceModelPath)
    {
        using var stream = File.OpenRead(sentencePieceModelPath);
        _spm = SentencePieceTokenizer.Create(stream, addBeginningOfSentence: false, addEndOfSentence: false);
    }

    public long[] Encode(string text, int maxTokens)
    {
        var pieces = _spm.EncodeToIds(text);
        var bodyLength = Math.Min(pieces.Count, maxTokens - 2);

        var ids = new long[bodyLength + 2];
        ids[0] = Bos;
        for (var i = 0; i < bodyLength; i++)
        {
            // fairseq vocabulary = sentencepiece id + 1, except sentencepiece <unk> (0) which is 3
            var id = pieces[i];
            ids[i + 1] = id == 0 ? Unk : id + 1L;
        }
        ids[^1] = Eos;
        return ids;
    }

    /// <summary>
    /// A query and a document read together by a cross-encoder, XLM-R pair layout: &lt;s&gt; query &lt;/s&gt;&lt;/s&gt; document &lt;/s&gt;.
    /// The query keeps its words (it is short); the document is cut to fit.
    /// </summary>
    public long[] EncodePair(string query, string document, int maxTokens)
    {
        var first = Encode(query, maxTokens / 2);                 // <s> query </s>
        var second = Encode(document, maxTokens - first.Length + 1); // <s> document </s>, its <s> becomes the second </s>
        var ids = new long[first.Length + second.Length];
        first.CopyTo(ids, 0);
        second.CopyTo(ids, first.Length);
        ids[first.Length] = Eos;
        return ids;
    }
}
