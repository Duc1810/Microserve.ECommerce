using Production.Application.Commons.Interfaces;
using Production.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Production.Application.Features.Queries.GetSugestproduct;
public class GetSuggestionQueryHandler : IQueryHandler<GetSuggestionsQuery, Result<List<string>>>
{
    private readonly IElasticsearchService _elasticsearchService;
    private readonly ILogger<GetSuggestionQueryHandler> _logger;

    public GetSuggestionQueryHandler(IElasticsearchService elasticsearchService, ILogger<GetSuggestionQueryHandler> logger)
    {
        _elasticsearchService = elasticsearchService;
        _logger = logger;
    }
    public async Task<Result<List<string>>> Handle(GetSuggestionsQuery request, CancellationToken cancellationToken)
    {
        try
        {
            var names = await _elasticsearchService.GetSuggestionsAsync(
                request.Prefix, Math.Clamp(request.Limit, 1, 20), cancellationToken);
            return Result<List<string>>.ResponseSuccess(names);
        }
        catch (SearchUnavailableException ex)
        {
            _logger.LogError(ex, "Search engine unavailable");
            return Result<List<string>>.ResponseError(
                code: ErrorCodes.ServiceUnavailable,
                message: "Search is temporarily unavailable",
                status: HttpStatusCode.ServiceUnavailable);
        }
    }
}

