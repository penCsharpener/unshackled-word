using FluentValidation;
using UnshackledWord.Application.Features.Speakers.AiRun;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Infrastructure.Speakers.AiRun;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerAi;

public static class SpeakerAiHttp
{
    /// <summary>400 bad input, 404 nothing left to ask, 409 a run is active.</summary>
    public static int StatusOf(SpeakerRunOutcomeKind outcome) => outcome switch
    {
        SpeakerRunOutcomeKind.NotFound => StatusCodes.Status404NotFound,
        SpeakerRunOutcomeKind.Conflict => StatusCodes.Status409Conflict,
        SpeakerRunOutcomeKind.BadRequest => StatusCodes.Status400BadRequest,
        _ => StatusCodes.Status200OK,
    };
}

/// <summary>Selection, book, range and limit; a range lies in one book.</summary>
public sealed class SpeakerRunRangeValidator : AbstractValidator<SpeakerRunRangeRequest>
{
    public SpeakerRunRangeValidator()
    {
        RuleFor(x => x.Profile).NotEmpty();
        RuleFor(x => x.Selection).Must(SpeakerRunSelections.IsValid).WithMessage("selection must be gaps, uncertain, range or calibration.");
        RuleFor(x => x.BibleBookId).InclusiveBetween(1, 66).When(x => x.BibleBookId is not null);
        RuleFor(x => x.Limit).InclusiveBetween(1, SpeakerRunSelections.MaxLimit).When(x => x.Limit is not null);
        When(x => x.Selection == SpeakerRunSelections.Range, () =>
        {
            RuleFor(x => x.BibleBookId).NotNull();
            RuleFor(x => x.FromChapter).NotNull().InclusiveBetween(1, 999);
            RuleFor(x => x.ToChapter).NotNull().InclusiveBetween(1, 999);
            RuleFor(x => x.FromVerse).NotNull().InclusiveBetween(0, 999);
            RuleFor(x => x.ToVerse).NotNull().InclusiveBetween(0, 999);
            RuleFor(x => x)
                .Must(x => x.FromChapter * 1000 + x.FromVerse <= x.ToChapter * 1000 + x.ToVerse)
                .WithName("range")
                .WithMessage("The range ends before it starts.")
                .When(x => x is { FromChapter: not null, FromVerse: not null, ToChapter: not null, ToVerse: not null });
        });
    }
}
