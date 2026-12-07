using Production.Application.Search;
using Production.Domain.Entities.Catalog;

namespace Production.Application.Features.Commands.SearchSynonyms;

/// <summary>What an admin sends to create or change a rule.</summary>
public sealed record SearchSynonymRequest(SynonymKind Kind, IReadOnlyList<string> Triggers, string? Target, string? Note);

public sealed record SearchSynonymDto(int Id, SynonymKind Kind, IReadOnlyList<string> Triggers, string? Target, bool IsActive, string? Note, DateTime UpdatedAt)
{
    public static SearchSynonymDto From(SearchSynonym entity) =>
        new(entity.Id, entity.Kind, entity.Triggers, entity.Target, entity.IsActive, entity.Note, entity.UpdatedAt);
}

/// <summary>Shared by create and update, so both store rules in exactly the same shape.</summary>
internal static class SearchSynonymWriter
{
    /// <summary>Triggers are stored normalized (NFC, lower case, single spaces) so that matching never depends on how they were typed.</summary>
    public static void Apply(SearchSynonym entity, SearchSynonymRequest request)
    {
        entity.Kind = request.Kind;
        entity.Triggers = request.Triggers.Select(VietnameseText.Normalize).Distinct().ToList();
        entity.Target = request.Kind == SynonymKind.Filler ? null : request.Target?.Trim();
        entity.Note = request.Note?.Trim();
        entity.UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Triggers already used by another active rule: one wording must mean one thing.</summary>
    public static async Task<List<string>> FindTakenTriggersAsync(
        IGenericRepository<SearchSynonym> repository, SearchSynonymRequest request, int? exceptId)
    {
        var wanted = request.Triggers.Select(VietnameseText.Normalize).ToHashSet();
        var active = await repository.GetAllByPropertyAsync(s => s.IsActive && s.Id != (exceptId ?? 0));
        return active.SelectMany(s => s.Triggers).Where(wanted.Contains).Distinct().ToList();
    }
}
