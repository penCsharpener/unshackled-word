using FluentValidation;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Composition;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionRuns;

public sealed class CompositionRunRangeValidator : AbstractValidator<CompositionRunRangeRequest>
{
    public CompositionRunRangeValidator()
    {
        RuleFor(x => x.Language).NotEmpty().Must(l => CompositionRunService.LanguageId(l) is not null).WithMessage("language must be greek, hebrew or aramaic.");
        RuleFor(x => x.FromRank).GreaterThanOrEqualTo(1);
        RuleFor(x => x.ToRank).GreaterThanOrEqualTo(x => x.FromRank).When(x => x.ToRank is not null);
        RuleFor(x => x.Limit).InclusiveBetween(1, CompositionRunService.MaxLimit).When(x => x.Limit is not null);
        RuleFor(x => x.BatchSize).InclusiveBetween(1, CompositionRunExecutor.MaxBatchSize).When(x => x.BatchSize is not null);
        RuleFor(x => x.Profile).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Model).MaximumLength(200);
    }
}
