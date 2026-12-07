namespace Production.Application.Commons.Interfaces;

public interface IEmbeddingService
{
    /// <summary>Length of every vector this service returns; the search index is created with it.</summary>
    int Dimensions { get; }

    /// <summary>Embeds a text that will be stored in the index. Empty array on failure.</summary>
    Task<float[]> GetDocumentVectorAsync(string text, CancellationToken cancellationToken = default);

    /// <summary>Embeds what a user typed. Empty array on failure.</summary>
    Task<float[]> GetQueryVectorAsync(string text, CancellationToken cancellationToken = default);

    Task<bool> IsHealthyAsync(CancellationToken cancellationToken = default);
}
