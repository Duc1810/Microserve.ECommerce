using Production.Domain.Entities.Catalog;

namespace Production.Application.Features.Commands.SearchSynonyms;

public sealed record UpdateSearchSynonymCommand(int Id, SearchSynonymRequest Request) : ICommand<Result<SearchSynonymDto>>;

public sealed class UpdateSearchSynonymCommandValidator : AbstractValidator<UpdateSearchSynonymCommand>
{
    public UpdateSearchSynonymCommandValidator(SearchSynonymRequestValidator request)
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Request).SetValidator(request);
    }
}

public sealed class UpdateSearchSynonymCommandHandler : ICommandHandler<UpdateSearchSynonymCommand, Result<SearchSynonymDto>>
{
    private readonly IUnitOfWork _unitOfWork;

    public UpdateSearchSynonymCommandHandler(IUnitOfWork unitOfWork) => _unitOfWork = unitOfWork;

    public async Task<Result<SearchSynonymDto>> Handle(UpdateSearchSynonymCommand command, CancellationToken cancellationToken)
    {
        var repository = _unitOfWork.GetRepository<SearchSynonym>();
        var entity = await repository.FindAsync(command.Id);
        if (entity is null)
            return Result<SearchSynonymDto>.ResponseError(ErrorCodes.NotFound, $"Rule {command.Id} not found", HttpStatusCode.NotFound);

        var taken = await SearchSynonymWriter.FindTakenTriggersAsync(repository, command.Request, exceptId: command.Id);
        if (taken.Count > 0)
            return Result<SearchSynonymDto>.ResponseError(ErrorCodes.Conflict,
                $"Already used by another active rule: {string.Join(", ", taken)}", HttpStatusCode.Conflict);

        SearchSynonymWriter.Apply(entity, command.Request);
        await repository.UpdateAsync(entity);
        await _unitOfWork.SaveAsync();

        return Result<SearchSynonymDto>.ResponseSuccess(SearchSynonymDto.From(entity), "Rule updated; call reload to apply it now");
    }
}
