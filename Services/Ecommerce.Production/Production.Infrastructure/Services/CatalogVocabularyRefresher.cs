using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using product.Infrastructure.Data;
using Production.Application.Commons.Interfaces;
using Production.Application.Search;
using Production.Domain.Entities;
using Production.Domain.Entities.Catalog;

namespace Production.Infrastructure.Services;

/// <summary>
/// Reads products, categories, tags and search rules, builds one immutable vocabulary and swaps it in.
/// Used by the periodic sync and by the admin "reload" endpoint.
/// </summary>
public sealed class CatalogVocabularyRefresher : ICatalogVocabularyRefresher
{
    private readonly ApplicationDbContext _dbContext;
    private readonly CatalogVocabularyProvider _provider;
    private readonly ILogger<CatalogVocabularyRefresher> _logger;

    public CatalogVocabularyRefresher(ApplicationDbContext dbContext, CatalogVocabularyProvider provider, ILogger<CatalogVocabularyRefresher> logger)
    {
        _dbContext = dbContext;
        _provider = provider;
        _logger = logger;
    }

    public async Task<CatalogVocabularyStats> RefreshAsync(CancellationToken cancellationToken = default)
    {
        var products = await LoadProductsAsync(cancellationToken);
        var live = products.Select(p => p.Id).ToHashSet();
        var categories = await LoadCategoriesAsync(live, cancellationToken);
        var tags = await LoadTagsAsync(live, cancellationToken);
        var (rules, ruleCount) = await LoadRulesAsync(cancellationToken);

        var vocabulary = CatalogVocabulary.Build(products, categories.Concat(tags).ToList(), rules);
        _provider.Replace(vocabulary);

        if (vocabulary.SkippedRuleTargets.Count > 0)
            _logger.LogWarning("Search rules skipped, no category or tag named: {Targets}", string.Join(", ", vocabulary.SkippedRuleTargets));
        _logger.LogInformation("Query vocabulary rebuilt: {Products} products, {Categories} categories, {Tags} tags, {Rules} rules",
            products.Count, categories.Count, tags.Count, ruleCount);

        return new CatalogVocabularyStats(products.Count, categories.Count, tags.Count, ruleCount, vocabulary.SkippedRuleTargets);
    }

    // Built with the same ProductDocument the index stores, so "how common is this word" is counted on
    // exactly the text that is matched (attributes such as "body: 4" made "4" look rare otherwise).
    private async Task<List<CatalogProduct>> LoadProductsAsync(CancellationToken cancellationToken)
    {
        var products = await _dbContext.Products
            .AsNoTracking()
            .Where(p => !p.IsDeleted)
            .Include(p => p.Brand)
            .Include(p => p.Variants)
            .Include(p => p.Attributes).ThenInclude(a => a.Attribute)
            .Include(p => p.Tags).ThenInclude(t => t.Tag)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        return products.Select(p =>
        {
            var document = ProductDocument.FromProduct(p);
            var searchable = $"{document.Brand} {document.SearchText} {string.Join(" ", document.Skus)}";
            return new CatalogProduct(p.Id, p.NameVi ?? p.Name, p.NameEn, p.Category, searchable);
        }).ToList();
    }

    private async Task<List<CatalogCategory>> LoadCategoriesAsync(HashSet<Guid> live, CancellationToken cancellationToken)
    {
        var categories = await _dbContext.Categories
            .AsNoTracking()
            .Select(c => new { c.Id, c.ParentId, c.NameVi, c.NameEn, ProductIds = c.Products.Select(pc => pc.ProductId).ToList() })
            .ToListAsync(cancellationToken);
        var parents = categories.Where(c => c.ParentId.HasValue).Select(c => c.ParentId!.Value).ToHashSet();

        return categories
            .Select(c => new CatalogCategory(c.Id, c.NameVi, c.NameEn, c.ProductIds.Where(live.Contains).ToList(), IsGroup: parents.Contains(c.Id)))
            .ToList();
    }

    private async Task<List<CatalogCategory>> LoadTagsAsync(HashSet<Guid> live, CancellationToken cancellationToken)
    {
        var tags = await _dbContext.Tags
            .AsNoTracking()
            .Select(t => new { t.Id, t.NameVi, t.NameEn, ProductIds = t.Products.Select(pt => pt.ProductId).ToList() })
            .ToListAsync(cancellationToken);

        return tags
            .Select(t => new CatalogCategory(t.Id, t.NameVi, t.NameEn, t.ProductIds.Where(live.Contains).ToList(), IsTag: true))
            .ToList();
    }

    /// <summary>
    /// The active rules; the built-in defaults when the table is empty or cannot be read (not migrated yet).
    /// Rules improve the search, so losing them must never stop the catalog words or the index from refreshing.
    /// </summary>
    private async Task<(SearchRules Rules, int Count)> LoadRulesAsync(CancellationToken cancellationToken)
    {
        List<SearchSynonym> rows;
        try
        {
            rows = await _dbContext.SearchSynonyms
                .AsNoTracking()
                .Where(s => s.IsActive)
                .OrderBy(s => s.Id)
                .ToListAsync(cancellationToken);
        }
        catch (DbException ex)
        {
            _logger.LogError(ex, "Search rules could not be read, using the built-in defaults");
            return (SearchRules.Default, DefaultSearchRules.Definitions.Count);
        }

        if (rows.Count == 0)
        {
            _logger.LogWarning("No active search rules in the database, using the built-in defaults");
            return (SearchRules.Default, DefaultSearchRules.Definitions.Count);
        }
        return (SearchRules.From(rows.Select(SynonymDefinition.From)), rows.Count);
    }
}
