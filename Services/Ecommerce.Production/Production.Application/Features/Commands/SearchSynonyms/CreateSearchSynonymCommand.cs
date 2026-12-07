using Production.Domain.Entities.Catalog;

namespace Production.Application.Features.Commands.SearchSynonyms;

public sealed record CreateSearchSynonymCommand(SearchSynonymRequest Request) : ICommand<Result<SearchSynonymDto>>;

public sealed class CreateSearchSynonymCommandValidator : AbstractValidator<CreateSearchSynonymCommand>
{
    public CreateSearchSynonymCommandValidator(SearchSynonymRequestValidator request) =>
        RuleFor(x => x.Request).SetValidator(request);
}

public sealed class CreateSearchSynonymCommandHandler : ICommandHandler<CreateSearchSynonymCommand, Result<SearchSynonymDto>>
{
    private readonly IUnitOfWork _unitOfWork;

    public CreateSearchSynonymCommandHandler(IUnitOfWork unitOfWork) => _unitOfWork = unitOfWork;

    public async Task<Result<SearchSynonymDto>> Handle(CreateSearchSynonymCommand command, CancellationToken cancellationToken)
    {
        var repository = _unitOfWork.GetRepository<SearchSynonym>();
        var taken = await SearchSynonymWriter.FindTakenTriggersAsync(repository, command.Request, exceptId: null);
        if (taken.Count > 0)
            return Result<SearchSynonymDto>.ResponseError(ErrorCodes.Conflict,
                $"Already used by another active rule: {string.Join(", ", taken)}", HttpStatusCode.Conflict);

        var entity = new SearchSynonym { IsActive = true };
        SearchSynonymWriter.Apply(entity, command.Request);
        await repository.AddAsync(entity);
        await _unitOfWork.SaveAsync();

        return Result<SearchSynonymDto>.ResponseSuccess(SearchSynonymDto.From(entity), "Rule created; call reload to apply it now");
    }
}
