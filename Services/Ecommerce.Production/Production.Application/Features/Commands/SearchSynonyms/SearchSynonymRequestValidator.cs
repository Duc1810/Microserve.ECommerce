using Production.Application.Search;
using Production.Domain.Entities.Catalog;

namespace Production.Application.Features.Commands.SearchSynonyms;

public sealed class SearchSynonymRequestValidator : AbstractValidator<SearchSynonymRequest>
{
    private const int MaxTriggers = 20;
    private const int MaxTriggerLength = 50;

    public SearchSynonymRequestValidator(CatalogVocabularyProvider vocabulary)
    {
        RuleFor(x => x.Kind).IsInEnum();

        RuleFor(x => x.Triggers)
            .NotEmpty().WithMessage("At least one trigger is required")
            .Must(t => t.Count <= MaxTriggers).WithMessage($"At most {MaxTriggers} triggers per rule");
        RuleForEach(x => x.Triggers)
            .Must(t => !string.IsNullOrWhiteSpace(t) && t.Trim().Length <= MaxTriggerLength)
            .WithMessage($"Each trigger must be 1-{MaxTriggerLength} characters");

        RuleFor(x => x.Target)
            .Empty().When(x => x.Kind == SynonymKind.Filler).WithMessage("A filler rule has no target")
            .NotEmpty().When(x => x.Kind != SynonymKind.Filler).WithMessage("Target is required")
            .MaximumLength(255);

        // a category rule pointing at nothing would silently do nothing
        RuleFor(x => x.Target)
            .Must(name => vocabulary.Current.FindByName(name!.Trim()) is not null)
            .When(x => x.Kind == SynonymKind.Category && !string.IsNullOrWhiteSpace(x.Target))
            .WithMessage(x => $"No category or tag is named \"{x.Target}\"");

        RuleFor(x => x.Note).MaximumLength(500);
    }
}
