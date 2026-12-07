using Elastic.Clients.Elasticsearch;
using Elastic.Clients.Elasticsearch.Aggregations;
using Elastic.Clients.Elasticsearch.Core.Search;
using Elastic.Clients.Elasticsearch.IndexManagement;
using Elastic.Clients.Elasticsearch.QueryDsl;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Production.Application.Commons.Interfaces;
using Production.Application.Commons.Options;
using Production.Application.Dtos.Products;
using Production.Application.Search;
using Production.Domain.Entities;

namespace Production.Infrastructure.Services;

public class ElasticsearchService : IElasticsearchService
{
    // members of a detected category that no retriever returned are fetched up to this many
    private const int MaxCategoryMembers = 100;
    private readonly ElasticsearchClient _client;
    private readonly SearchOptions _options;
    private readonly ILogger<ElasticsearchService> _logger;
    private readonly int _vectorDims;
    private readonly IReranker _reranker;
    private readonly RerankOptions _rerankOptions;

    public ElasticsearchService(ElasticsearchClient client, IOptions<SearchOptions> options,
        IEmbeddingService embedding, IReranker reranker, IOptions<RerankOptions> rerankOptions, ILogger<ElasticsearchService> logger)
    {
        _client = client;
        _options = options.Value;
        _logger = logger;
        _vectorDims = embedding.Dimensions;
        _reranker = reranker;
        _rerankOptions = rerankOptions.Value;
    }

    private string Alias => _options.IndexAlias;

    public async Task InitialIndexAsync(CancellationToken cancellationToken = default)
    {
        var current = await _client.Indices.GetAliasAsync(new GetAliasRequest(Names.Parse(Alias)), cancellationToken);
        var currentIndices = current.IsValidResponse ? current.Aliases.Keys.Select(k => k.ToString()).ToList() : new List<string>();
        if (currentIndices.Contains(_options.IndexName)) return;

        var exists = await _client.Indices.ExistsAsync(_options.IndexName, cancellationToken);
        if (!exists.Exists)
        {
            var created = await _client.Indices.CreateAsync(_options.IndexName, c => c
                .Settings(s => s
                    .Analysis(a => a
                        // lower-case + strip accents, so "giay" matches "giày"
                        .Analyzers(an => an.Custom("folding", f => f
                            .Tokenizer("standard")
                            .Filter(new[] { "lowercase", "asciifolding" })))
                        .Normalizers(n => n.Custom("folding_keyword", f => f
                            .Filter(new[] { "lowercase", "asciifolding" })))))
                .Mappings(m => m
                    .Properties<ProductDocument>(p => p
                        .Keyword(k => k.Id)
                        .Text(t => t.Name, t => t
                            .Analyzer("folding")
                            .Fields(f => f
                                .Keyword("keyword")
                                .SearchAsYouType("suggest", s => s.Analyzer("folding"))))
                        .Text(t => t.Description, t => t.Analyzer("folding"))
                        .Text(t => t.NameEn!, t => t.Analyzer("folding"))
                        .Text(t => t.Brand!, t => t.Analyzer("folding"))
                        .Text(t => t.SearchText, t => t.Analyzer("folding"))
                        .Keyword(k => k.Skus, k => k.Normalizer("folding_keyword"))
                        .Keyword(k => k.Category, k => k.Normalizer("folding_keyword"))
                        .DoubleNumber(n => n.Price)
                        .DoubleNumber(n => n.AlcoholPct!)
                        .Text(t => t.Region!, t => t.Analyzer("folding"))
                        .Text(t => t.Grapes!, t => t.Analyzer("folding"))
                        .IntegerNumber(n => n.Quantity)
                        .Boolean(b => b.InStock)
                        .Keyword(k => k.ImageFile, k => k.Index(false))
                        .Date(d => d.IndexedAt)
                        .DenseVector(v => v.Vector!, v => v
                            .Dims(_vectorDims)
                            .Index(true)
                            .Similarity("cosine"))
                        .Text(t => t.SemanticText, t => t.Index(false)))), cancellationToken);

            if (!created.IsValidResponse)
                throw new SearchUnavailableException($"Cannot create index '{_options.IndexName}': {created.DebugInformation}");
        }

        // one atomic call: the alias never points at two indices; old indices stay on disk for rollback
        var actions = new List<IndexUpdateAliasesAction>();
        foreach (var old in currentIndices)
            actions.Add(IndexUpdateAliasesAction.Remove(new RemoveAction { Index = old, Alias = Alias }));
        actions.Add(IndexUpdateAliasesAction.Add(new AddAction { Index = _options.IndexName, Alias = Alias }));
        var aliased = await _client.Indices.UpdateAliasesAsync(new UpdateAliasesRequest { Actions = actions }, cancellationToken);
        if (!aliased.IsValidResponse)
            throw new SearchUnavailableException($"Cannot point alias '{Alias}' at '{_options.IndexName}': {aliased.DebugInformation}");

        _logger.LogInformation("Search alias '{Alias}' now points at '{Index}' (was: {Old})",
            Alias, _options.IndexName, currentIndices.Count == 0 ? "none" : string.Join(", ", currentIndices));
    }

    public async Task IndexProductAsync(Domain.Entities.Product product, CancellationToken cancellationToken = default)
    {
        var document = ProductDocument.FromProduct(product);
        var response = await _client.IndexAsync(document, i => i.Index(Alias).Id(document.Id.ToString()), cancellationToken);
        if (!response.IsValidResponse)
            throw new SearchUnavailableException($"Cannot index product {product.Id}: {response.DebugInformation}");
    }

    public async Task BulkIndexProductDocumentAsync(IReadOnlyCollection<ProductDocument> products, CancellationToken cancellationToken = default)
    {
        if (products.Count == 0) return;

        var response = await _client.BulkAsync(b => b
            .Index(Alias)
            .IndexMany(products, (op, doc) => op.Id(doc.Id.ToString())), cancellationToken);

        // A bulk request can succeed as a whole while single documents are rejected.
        if (!response.IsValidResponse || response.Errors)
        {
            var first = response.ItemsWithErrors.FirstOrDefault()?.Error?.Reason ?? response.DebugInformation;
            throw new SearchUnavailableException($"Bulk index failed: {first}");
        }
    }

    public async Task<long> DeleteIndexedBeforeAsync(DateTime cutoffUtc, CancellationToken cancellationToken = default)
    {
        await _client.Indices.RefreshAsync(Alias, cancellationToken);
        var response = await _client.DeleteByQueryAsync<ProductDocument>(Alias, d => d
            .Query(q => q.Range(r => r.DateRange(dr => dr.Field(f => f.IndexedAt).Lt(cutoffUtc)))), cancellationToken);

        if (!response.IsValidResponse)
            throw new SearchUnavailableException($"Cannot remove stale documents: {response.DebugInformation}");

        return response.Deleted ?? 0;
    }

    public async Task<(List<ProductDocument> Products, long TotalCount)> SearchProductsAsync(
        string? searchTerm, SearchFilter filter, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var must = new List<Query>();
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            must.Add(new MultiMatchQuery
            {
                Query = searchTerm,
                Fields = new[] { "name^2", "description" },
                Fuzziness = new Fuzziness("AUTO"),
                Operator = Operator.Or
            });
        }

        var response = await SearchAsync(new SearchRequest(Alias)
        {
            Query = new BoolQuery { Must = must, Filter = BuildFilters(filter) },
            From = (page - 1) * pageSize,
            Size = pageSize,
            Sort = new List<SortOptions>
            {
                SortOptions.Score(new ScoreSort { Order = SortOrder.Desc }),
                SortOptions.Field("name.keyword"!, new FieldSort { Order = SortOrder.Asc })
            }
        }, cancellationToken);

        return (response.Documents.ToList(), response.Total);
    }

    /// <summary>Executes a <see cref="QueryPlan"/>; every decision (weights, pins, category) was made by the analyzer.</summary>
    public async Task<(List<ProductSearchResult> Products, long TotalCount)> HyridSearchProductsAsync(
        QueryPlan plan, float[]? queryVector, SearchFilter filter, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var filters = BuildFilters(filter);

        // keyword and vector candidates in parallel; the vector side is skipped when the plan gives it no weight
        var lexicalTask = SearchAsync(new SearchRequest(Alias)
        {
            Size = _options.CandidatesPerMethod,
            Query = LexicalQuery(plan, filters)
        }, cancellationToken);
        var vectorTask = plan.Weights.Vector > 0
            ? VectorSearchAsync(queryVector, filters, cancellationToken)
            : Task.FromResult<IReadOnlyCollection<Hit<ProductDocument>>>(Array.Empty<Hit<ProductDocument>>());
        await Task.WhenAll(lexicalTask, vectorTask);

        var documents = new Dictionary<Guid, ProductDocument>();
        var lexical = Collect(lexicalTask.Result.Hits, documents);
        var vector = Collect(vectorTask.Result, documents);

        var lists = new List<RankedList>
        {
            new("bm25", lexical, plan.Weights.Lexical),
            new("vector", vector, plan.Weights.Vector)
        };
        var members = plan.CategoryProductIds.ToHashSet();
        if (members.Count > 0)
        {
            // Members of the detected category: first in the order the retrievers found them, then the members
            // outside both top-k lists (a top 20 must never hide the rest of a category the shopper asked for).
            var found = vector.Concat(lexical).Where(members.Contains).Distinct().ToList();
            var rest = await LoadByIdsAsync(
                plan.CategoryProductIds.Where(id => !found.Contains(id)).Take(MaxCategoryMembers).ToList(),
                filters, documents, cancellationToken);
            lists.Add(new("category", found.Concat(rest).ToList(), plan.Weights.Category));
        }

        var pins = await LoadByIdsAsync(plan.PinnedIds, filters, documents, cancellationToken);
        if (pins.Count > 0) lists.Add(new("pin", pins, 0)); // pins are placed first below, not scored
        var fused = RankFusion.Fuse(lists);
        var scores = fused.ToDictionary(x => x.Key, x => x.Value.Score);

        var ordered = pins
            .Concat(scores.OrderByDescending(x => x.Value).ThenBy(x => x.Key).Select(x => x.Key)) // stable between pages
            .Distinct()
            .ToList();
        ordered = InProductLine(ordered, plan.LineTerms, pins, documents);
        ordered = await RerankAsync(plan, ordered, pins, scores, documents, cancellationToken);

        // Category membership and pinned names take precedence. Free text needs catalog evidence.
        List<Guid> matched;
        if (members.Count > 0)
            matched = ordered.Where(members.Contains).OrderByDescending(pins.Contains).ToList();
        else if ((plan.Type == QueryType.Name && plan.PinnedIds.Count > 0) || pins.Count > 0)
            matched = pins.ToList();
        else if (plan.Type == QueryType.Sku || plan.Filter is { IsEmpty: false } && plan.KeyTerms.Count == 0 && plan.UnknownTerms.Count == 0)
            matched = ordered;
        else
            matched = ordered.Where(id => Evidence(documents[id], plan) is not null).ToList();

        var partial = plan.Type == QueryType.Free && matched.Count == 0 && plan.LineTerms?.Count > 0 && plan.KeyTerms.Count > 0;
        if (partial)
            matched = ordered.Where(id => CountKeyTerms(documents[id], plan.KeyTerms) > 0).ToList();
        var related = matched.Count == 0;
        var shown = related && plan.Type == QueryType.Free && (plan.LineTerms?.Count > 0 || plan.Filter is { IsEmpty: false }) ? ordered : matched;

        var size = Math.Min(pageSize, _options.MaxResults);
        var lexicalSet = lexical.ToHashSet();
        var results = shown
            .Skip((page - 1) * size)
            .Take(size)
            .Select(id => new ProductSearchResult
            {
                Product = documents[id],
                Score = Math.Round(scores.GetValueOrDefault(id), 5),
                Related = related,
                EvidenceExcerpt = !related && plan.Type == QueryType.Free ? Excerpt(documents[id], plan) : null,
                Partial = partial,
                MatchedBy = fused[id].MatchedBy.ToList(),
                MatchReason = pins.Contains(id) ? "name"
                    : members.Contains(id) ? $"category: {plan.CategoryName}"
                    : plan.Type == QueryType.Sku ? "sku"
                    : Evidence(documents[id], plan) is string evidence ? $"phrase: {evidence}"
                    : CountKeyTerms(documents[id], plan.KeyTerms) > 0 ? $"key terms: {string.Join(", ", plan.KeyTerms.Where(t => ContainsTerm(DocumentText(documents[id]), t)))}"
                    : lexicalSet.Contains(id) ? "keyword"
                    : "similar meaning"
            })
            .ToList();

        return (results, related ? 0 : matched.Count);
    }

    // folded words of a document, space padded so that a phrase key term ("hai san") matches whole words only
    private static string DocumentText(ProductDocument d) =>
        $" {string.Join(" ", VietnameseText.Tokens(string.Join(" ", d.Name, d.NameEn, d.Brand, string.Join(" ", d.Category),
            d.SearchText, string.Join(" ", d.Skus))))} ";

    private static string? Evidence(ProductDocument document, QueryPlan plan)
    {
        if (plan.EvidencePhrases is not { Count: > 0 } phrases) return null;
        var words = VietnameseText.Words($"{document.SearchText} {document.Name} {document.NameEn}");
        var text = $" {string.Join(" ", words)} ";
        // Canonical food terms retain their spelling: cua (crab) differs from của (of).
        return phrases.FirstOrDefault(term => ContainsTerm(text, term));
    }

    private static string? Excerpt(ProductDocument document, QueryPlan plan)
    {
        var term = Evidence(document, plan);
        if (term is null) return null;
        var source = document.SearchText;
        var pattern = @"(?<![\p{L}\p{N}])" + System.Text.RegularExpressions.Regex.Escape(term) + @"(?![\p{L}\p{N}])";
        var match = System.Text.RegularExpressions.Regex.Match(source, pattern,
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        if (!match.Success) return null;
        var start = Math.Max(0, match.Index - 55);
        var end = Math.Min(source.Length, match.Index + match.Length + 65);
        return source[start..end].Trim();
    }

    private static bool ContainsTerm(string documentText, string term) =>
        documentText.Contains($" {term} ", StringComparison.Ordinal);

    /// <summary>
    /// "sake ăn với hải sản": only sake, although wine descriptions mention seafood more often.
    /// Named products stay (the shopper asked for them by name). When nothing in the line passes the
    /// filters ("vang dưới 500k" while no wine has a price), the answer is "none", never another line.
    /// </summary>
    private static List<Guid> InProductLine(
        List<Guid> ordered, IReadOnlyList<string>? lineTerms, IReadOnlyCollection<Guid> pins, Dictionary<Guid, ProductDocument> documents)
    {
        if (lineTerms is not { Count: > 0 }) return ordered;

        return ordered
            .Where(id => pins.Contains(id) || lineTerms.All(t => ContainsTerm(DocumentText(documents[id]), t)))
            .ToList();
    }

    /// <summary>
    /// Reorders the best fused candidates by reading query and product together (cross-encoder).
    /// final = weight * reranker score + (1 - weight) * fused score scaled to 0..1.
    /// Skipped for product codes and a single named product (nothing to reorder), and when the
    /// reranker is off, slow or failing (then the fused order stands).
    /// </summary>
    private async Task<List<Guid>> RerankAsync(QueryPlan plan, List<Guid> ordered, IReadOnlyCollection<Guid> pins,
        Dictionary<Guid, double> scores, Dictionary<Guid, ProductDocument> documents, CancellationToken cancellationToken)
    {
        var candidates = ordered.Where(id => !pins.Contains(id)).Take(_rerankOptions.Candidates).ToList();
        if (plan.Type == QueryType.Sku || pins.Count == 1 || candidates.Count < 3) return ordered;

        var relevance = await _reranker.ScoreAsync(plan.VectorText, candidates.Select(id => documents[id].SemanticText).ToList(), cancellationToken);
        if (relevance.Count != candidates.Count) return ordered;

        var maxFused = candidates.Max(id => scores.GetValueOrDefault(id));
        var weight = _rerankOptions.Weight;
        var reranked = candidates
            .Select((id, i) => (Id: id, Score: weight * relevance[i] + (1 - weight) * (maxFused > 0 ? scores.GetValueOrDefault(id) / maxFused : 0)))
            .OrderByDescending(x => x.Score)
            .Select(x => x.Id);

        return ordered.Where(pins.Contains)
            .Concat(reranked)
            .Concat(ordered.Where(id => !pins.Contains(id)).Skip(candidates.Count))
            .ToList();
    }

    private static int CountKeyTerms(ProductDocument d, IReadOnlyList<string> keyTerms)
    {
        if (keyTerms.Count == 0) return 0;
        var text = DocumentText(d);
        return keyTerms.Count(t => ContainsTerm(text, t));
    }

    private static Query LexicalQuery(QueryPlan plan, List<Query> filters)
    {
        if (plan.Type == QueryType.Sku)
            return new BoolQuery { Filter = filters.Append<Query>(new TermQuery("skus"!) { Value = plan.Text }).ToList() };

        var should = new List<Query>
        {
            new MultiMatchQuery
            {
                Query = plan.LexicalText,
                Type = TextQueryType.BestFields,
                // the name in the shopper's language counts most
                Fields = plan.PreferEnglish
                    ? new[] { "nameEn^3", "name^2", "brand^2", "category", "searchText" }
                    : new[] { "name^3", "nameEn^2", "brand^2", "category", "searchText" },
                Operator = Operator.Or,
                // typos only on words of 6+ letters: unaccented Vietnamese syllables are 2-5 letters
                // and one edit turns "uong" into "hong" or "kho" into "khi"
                Fuzziness = new Fuzziness("AUTO:6,9")
            }
        };

        return new BoolQuery { Filter = filters, Should = should, MinimumShouldMatch = 1 };
    }

    private static List<Guid> Collect(IReadOnlyCollection<Hit<ProductDocument>> hits, Dictionary<Guid, ProductDocument> documents)
    {
        var ids = new List<Guid>(hits.Count);
        foreach (var hit in hits)
        {
            documents.TryAdd(hit.Source!.Id, hit.Source!);
            ids.Add(hit.Source!.Id);
        }
        return ids;
    }

    /// <summary>The given products that pass the filters, in the given order; fetched when no candidate list returned them.</summary>
    private async Task<List<Guid>> LoadByIdsAsync(
        IReadOnlyList<Guid> pinned, List<Query> filters, Dictionary<Guid, ProductDocument> documents, CancellationToken cancellationToken)
    {
        if (pinned.Count == 0) return new List<Guid>();

        var missing = pinned.Where(id => !documents.ContainsKey(id)).ToList();
        if (missing.Count > 0)
        {
            var response = await SearchAsync(new SearchRequest(Alias)
            {
                Size = missing.Count,
                Query = new BoolQuery
                {
                    Filter = filters.Append(new TermsQuery
                    {
                        Field = "id"!,
                        Term = new TermsQueryField(missing.Select(id => FieldValue.String(id.ToString())).ToList())
                    }).ToList()
                }
            }, cancellationToken);
            Collect(response.Hits, documents);
        }

        return pinned.Where(documents.ContainsKey).ToList();
    }

    private async Task<IReadOnlyCollection<Hit<ProductDocument>>> VectorSearchAsync(
        float[]? vector, List<Query> filters, CancellationToken cancellationToken)
    {
        if (vector is not { Length: > 0 }) return Array.Empty<Hit<ProductDocument>>();

        try
        {
            var response = await SearchAsync(new SearchRequest(Alias)
            {
                Size = _options.CandidatesPerMethod,
                Knn = new List<KnnSearch>
                {
                    new()
                    {
                        Field = "vector"!,
                        QueryVector = vector,
                        k = _options.CandidatesPerMethod,
                        NumCandidates = Math.Max(_options.KnnNumCandidates, _options.CandidatesPerMethod),
                        Filter = filters,
                        Similarity = _options.MinSimilarity
                    }
                }
            }, cancellationToken);

            return response.Hits;
        }
        catch (SearchUnavailableException ex)
        {
            // Keyword results are still useful when only the vector side is broken.
            _logger.LogError(ex, "Vector search failed, falling back to keyword results");
            return Array.Empty<Hit<ProductDocument>>();
        }
    }

    private async Task<SearchResponse<ProductDocument>> SearchAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        // the vector is never needed by callers and is the largest part of a document
        request.Source = new SourceConfig(new SourceFilter { Excludes = "vector"! });

        var response = await _client.SearchAsync<ProductDocument>(request, cancellationToken);
        if (!response.IsValidResponse)
            throw new SearchUnavailableException($"Elasticsearch search failed: {response.DebugInformation}");

        return response;
    }

    private static List<Query> BuildFilters(SearchFilter filter)
    {
        var filters = new List<Query>();

        if (!string.IsNullOrWhiteSpace(filter.Category))
            filters.Add(new TermQuery("category"!) { Value = filter.Category });

        if (filter.MinPrice.HasValue || filter.MaxPrice.HasValue)
        {
            // price 0 means "ask the shop" (the wines are published without a price): unknown, so never "below 500k"
            filters.Add(new NumberRangeQuery("price"!) { Gt = 0 });
            var range = new NumberRangeQuery("price"!);
            if (filter.MinPrice is decimal min)
            {
                if (filter.MinPriceExclusive) range.Gt = (double)min;
                else range.Gte = (double)min;
            }
            if (filter.MaxPrice is decimal max)
            {
                if (filter.MaxPriceExclusive) range.Lt = (double)max;
                else range.Lte = (double)max;
            }
            filters.Add(range);
        }

        if (filter.InStockOnly)
            filters.Add(new TermQuery("inStock"!) { Value = true });

        if (filter.MinAlcohol.HasValue || filter.MaxAlcohol.HasValue)
        {
            var range = new NumberRangeQuery("alcoholPct"!);
            if (filter.MinAlcohol is decimal min)
            {
                if (filter.MinAlcoholExclusive) range.Gt = (double)min;
                else range.Gte = (double)min;
            }
            if (filter.MaxAlcohol is decimal max)
            {
                if (filter.MaxAlcoholExclusive) range.Lt = (double)max;
                else range.Lte = (double)max;
            }
            filters.Add(range);
        }

        // region and grapes are free text written by the shop ("Pauillac, Bordeaux"), so they are matched by words
        if (!string.IsNullOrWhiteSpace(filter.Region))
            filters.Add(new MatchQuery("region"!) { Query = filter.Region, Operator = Operator.And });

        if (!string.IsNullOrWhiteSpace(filter.Grape))
            filters.Add(new MatchQuery("grapes"!) { Query = filter.Grape, Operator = Operator.And });

        return filters;
    }

    public async Task<List<string>> GetSuggestionsAsync(string prefix, int limit = 10, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(prefix)) return new List<string>();

        var response = await SearchAsync(new SearchRequest(Alias)
        {
            Size = limit,
            Query = new MultiMatchQuery
            {
                Query = prefix,
                Type = TextQueryType.BoolPrefix,
                Operator = Operator.And,
                Fields = new[] { "name.suggest", "name.suggest._2gram", "name.suggest._3gram" }
            }
        }, cancellationToken);

        return response.Documents.Select(d => d.Name).Distinct().ToList();
    }

    public async Task DeleteProductAsync(Guid productId, CancellationToken cancellationToken = default)
    {
        var response = await _client.DeleteAsync<ProductDocument>(Alias, productId.ToString(), cancellationToken);
        if (!response.IsValidResponse)
            _logger.LogWarning("Failed to delete product {ProductId}: {Error}", productId, response.DebugInformation);
    }

    public Task UpdateProductAsync(Domain.Entities.Product product, CancellationToken cancellationToken = default)
        => IndexProductAsync(product, cancellationToken);

    public async Task<Dictionary<string, long>> GetCategoryAggregationsAsync(CancellationToken cancellationToken = default)
    {
        var response = await SearchAsync(new SearchRequest(Alias)
        {
            Size = 0,
            Aggregations = new Dictionary<string, Aggregation>
            {
                ["categories"] = new TermsAggregation { Field = "category"!, Size = 100 }
            }
        }, cancellationToken);

        var categories = response.Aggregations?.GetStringTerms("categories");
        return categories?.Buckets.ToDictionary(b => b.Key.ToString() ?? "Unknown", b => b.DocCount)
               ?? new Dictionary<string, long>();
    }
}
