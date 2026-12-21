using FluentValidation;
using UnshackledWord.Domain.WebApi.Reading;

namespace UnshackledWord.Application.Features.Reading;

public static class ReadingLimits
{
    public const int MaxBookId = 66;
    public const int MaxChapter = 150;

    /// <summary>Above the longest chapter (Psalm 119, 176 verses).</summary>
    public const int MaxVerses = 200;
}

public sealed class GetChapterReadingRequestValidator : AbstractValidator<GetChapterReadingRequest>
{
    public GetChapterReadingRequestValidator()
    {
        RuleFor(x => x.BookId).InclusiveBetween(1, ReadingLimits.MaxBookId);
        RuleFor(x => x.Chapter).InclusiveBetween(1, ReadingLimits.MaxChapter);
    }
}

public sealed class MarkChapterReadingRequestValidator : AbstractValidator<MarkChapterReadingRequest>
{
    public MarkChapterReadingRequestValidator()
    {
        RuleFor(x => x.BookId).InclusiveBetween(1, ReadingLimits.MaxBookId);
        RuleFor(x => x.Chapter).InclusiveBetween(1, ReadingLimits.MaxChapter);
        RuleFor(x => x.Read).NotNull();
        RuleFor(x => x.Language).Must(l => l is null or "de" or "en").WithMessage("'Language' must be \"de\" or \"en\".");
        RuleFor(x => x.Verses)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(v => v.Length <= ReadingLimits.MaxVerses).WithMessage($"At most {ReadingLimits.MaxVerses} verses.")
            .Must(v => v.All(n => n is >= 1 and <= ReadingLimits.MaxVerses)).WithMessage($"Verse numbers must be between 1 and {ReadingLimits.MaxVerses}.")
            .Must(v => v.Distinct().Count() == v.Length).WithMessage("Verse numbers must be distinct.");
    }
}
