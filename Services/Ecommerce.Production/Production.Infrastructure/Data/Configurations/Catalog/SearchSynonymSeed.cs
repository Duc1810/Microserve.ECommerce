using Production.Application.Search;
using Production.Domain.Entities.Catalog;

namespace Production.Infrastructure.Data.Configurations.Catalog;

/// <summary>Seeds the SearchSynonyms table from <see cref="DefaultSearchRules"/>, the single list of default rules.</summary>
internal static class SearchSynonymSeed
{
    private static readonly DateTime SeededAt = new(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc);

    public static SearchSynonym[] Rules => DefaultSearchRules.Definitions
        .Select((rule, index) => new SearchSynonym
        {
            Id = index + 1,
            Kind = rule.Kind,
            Target = rule.Target,
            Triggers = rule.Triggers.ToList(),
            IsActive = true,
            Note = "seed",
            UpdatedAt = SeededAt
        })
        .ToArray();
}
