using Production.Application.Features.Commands.SearchSynonyms;
using Production.Domain.Entities.Catalog;

namespace Production.Application.Features.Queries.GetSearchSynonyms;

public sealed record GetSearchSynonymsQuery(SynonymKind? Kind, bool? Active) : IQuery<Result<IReadOnlyList<SearchSynonymDto>>>;

public sealed class GetSearchSynonymsQueryHandler : IQueryHandler<GetSearchSynonymsQuery, Result<IReadOnlyList<SearchSynonymDto>>>
{
    private readonly IUnitOfWork _unitOfWork;

    public GetSearchSynonymsQueryHandler(IUnitOfWork unitOfWork) => _unitOfWork = unitOfWork;

    public async Task<Result<IReadOnlyList<SearchSynonymDto>>> Handle(GetSearchSynonymsQuery query, CancellationToken cancellationToken)
    {
        var rules = await _unitOfWork.GetRepository<SearchSynonym>().GetAllByPropertyAsync(s =>
            (query.Kind == null || s.Kind == query.Kind) && (query.Active == null || s.IsActive == query.Active));

        IReadOnlyList<SearchSynonymDto> result = rules.OrderBy(s => s.Kind).ThenBy(s => s.Id).Select(SearchSynonymDto.From).ToList();
        return Result<IReadOnlyList<SearchSynonymDto>>.ResponseSuccess(result);
    }
}
