using Production.Application.Commons.Interfaces;

namespace Production.Application.Features.Commands.SearchSynonyms;

/// <summary>Applies rule changes now instead of at the next sync (up to 30 minutes later).</summary>
public sealed record ReloadSearchRulesCommand : ICommand<Result<CatalogVocabularyStats>>;

public sealed class ReloadSearchRulesCommandHandler : ICommandHandler<ReloadSearchRulesCommand, Result<CatalogVocabularyStats>>
{
    private readonly ICatalogVocabularyRefresher _refresher;

    public ReloadSearchRulesCommandHandler(ICatalogVocabularyRefresher refresher) => _refresher = refresher;

    public async Task<Result<CatalogVocabularyStats>> Handle(ReloadSearchRulesCommand command, CancellationToken cancellationToken) =>
        Result<CatalogVocabularyStats>.ResponseSuccess(await _refresher.RefreshAsync(cancellationToken), "Search rules reloaded");
}
