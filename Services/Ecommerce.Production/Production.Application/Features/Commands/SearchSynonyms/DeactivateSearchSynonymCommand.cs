using Production.Domain.Entities.Catalog;

namespace Production.Application.Features.Commands.SearchSynonyms;

/// <summary>Switches a rule off instead of deleting it, so what was tried stays visible.</summary>
public sealed record DeactivateSearchSynonymCommand(int Id) : ICommand<Result<SearchSynonymDto>>;

public sealed class DeactivateSearchSynonymCommandHandler : ICommandHandler<DeactivateSearchSynonymCommand, Result<SearchSynonymDto>>
{
    private readonly IUnitOfWork _unitOfWork;

    public DeactivateSearchSynonymCommandHandler(IUnitOfWork unitOfWork) => _unitOfWork = unitOfWork;

    public async Task<Result<SearchSynonymDto>> Handle(DeactivateSearchSynonymCommand command, CancellationToken cancellationToken)
    {
        var repository = _unitOfWork.GetRepository<SearchSynonym>();
        var entity = await repository.FindAsync(command.Id);
        if (entity is null)
            return Result<SearchSynonymDto>.ResponseError(ErrorCodes.NotFound, $"Rule {command.Id} not found", HttpStatusCode.NotFound);

        entity.IsActive = false;
        entity.UpdatedAt = DateTime.UtcNow;
        await repository.UpdateAsync(entity);
        await _unitOfWork.SaveAsync();

        return Result<SearchSynonymDto>.ResponseSuccess(SearchSynonymDto.From(entity), "Rule switched off; call reload to apply it now");
    }
}
