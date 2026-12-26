using FluentValidation;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.Models.BibleStructure;
using UnshackledWord.Domain.WebApi.Speakers;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Speakers;

/// <summary>HTTP status of a refused <see cref="SpeakerTagOutcome"/>.</summary>
public static class SpeakerTagHttp
{
    public static int StatusCode(SpeakerTagStatus status) => status switch
    {
        SpeakerTagStatus.NotFound => StatusCodes.Status404NotFound,
        SpeakerTagStatus.Stale => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest,
    };

    public static int StatusCode(SpeakerProposalStatus status) => status switch
    {
        SpeakerProposalStatus.NotFound => StatusCodes.Status404NotFound,
        SpeakerProposalStatus.Stale => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest,
    };
}

/// <summary>Book, chapter and both ends of a range; a range never leaves its chapter, which bounds its size.</summary>
public sealed class SpeakerTagRangeValidator : AbstractValidator<SpeakerTagRangeRequest>
{
    private static readonly Dictionary<int, BibleBook> Books = BibleBook.AllBooks;

    public SpeakerTagRangeValidator()
    {
        RuleFor(x => x.BibleBookId).InclusiveBetween(1, 66);
        RuleFor(x => x.Chapter)
            .Must((req, chapter) => !Books.TryGetValue(req.BibleBookId, out var book) || (chapter >= 1 && chapter <= book.VersesPerChapterHeb.Length))
            .WithMessage("Chapter does not exist in this book.");
        RuleFor(x => x.From).NotNull().SetValidator(new SpeakerWordAddressValidator()!);
        RuleFor(x => x.To).NotNull().SetValidator(new SpeakerWordAddressValidator()!);
        RuleFor(x => x.TagVersion).MaximumLength(64);
        RuleFor(x => x.Level).InclusiveBetween(0, 1000);
    }

    private sealed class SpeakerWordAddressValidator : AbstractValidator<SpeakerWordAddress>
    {
        public SpeakerWordAddressValidator()
        {
            RuleFor(x => x.Verse).InclusiveBetween(0, 999);
            RuleFor(x => x.Position).InclusiveBetween(0, 10_000);
            RuleFor(x => x.Occurrence).InclusiveBetween(0, 10).When(x => x.Occurrence is not null);
        }
    }
}
