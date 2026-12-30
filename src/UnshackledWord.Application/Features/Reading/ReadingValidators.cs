using FluentValidation;
using UnshackledWord.Domain.WebApi.Reading;

namespace UnshackledWord.Application.Features.Reading;

public static class ReadingLimits
{
    public const int MaxBookId = 66;
    public const int MaxChapter = 150;

    /// <summary>Above the longest chapter (Psalm 119, 176 verses).</summary>
    public const int MaxVerses = 200;

    /// <summary>Column <c>ReadingPasses.Name</c> is varchar(80).</summary>
    public const int MaxNameLength = 80;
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

public sealed class MarkBookReadingRequestValidator : AbstractValidator<MarkBookReadingRequest>
{
    public MarkBookReadingRequestValidator()
    {
        RuleFor(x => x.BookId).InclusiveBetween(1, ReadingLimits.MaxBookId);
        RuleFor(x => x.Chapter).InclusiveBetween(1, ReadingLimits.MaxChapter);
        RuleFor(x => x.Read).NotNull();
        RuleFor(x => x.Language).Must(l => l is null or "de" or "en").WithMessage("'Language' must be \"de\" or \"en\".");
    }
}

public sealed class CreateReadingPassRequestValidator : AbstractValidator<CreateReadingPassRequest>
{
    public CreateReadingPassRequestValidator()
    {
        RuleFor(x => x.Name).ValidName();
    }
}

public sealed class UpdateReadingPassRequestValidator : AbstractValidator<UpdateReadingPassRequest>
{
    public UpdateReadingPassRequestValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Name).ValidName().When(x => x.Name is not null);
        RuleFor(x => x).Must(x => x.Name is not null || x.Active is not null || x.Finished is not null)
            .WithMessage("At least one of 'name', 'active' and 'finished' is required.");
        RuleFor(x => x.Active).NotEqual(false)
            .WithMessage("'active' can only be set to true: activate another read-through or finish this one.");
        RuleFor(x => x).Must(x => !(x.Active == true && x.Finished == true))
            .WithMessage("A read-through cannot be activated and finished at once.");
    }
}

public sealed class DeleteReadingPassRequestValidator : AbstractValidator<DeleteReadingPassRequest>
{
    public DeleteReadingPassRequestValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
    }
}

public sealed class GetReadingOverviewRequestValidator : AbstractValidator<GetReadingOverviewRequest>
{
    public GetReadingOverviewRequestValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
    }
}

internal static class ReadingRuleExtensions
{
    /// <summary>The trimmed name is not empty and fits the column.</summary>
    public static IRuleBuilderOptions<T, string?> ValidName<T>(this IRuleBuilder<T, string?> rule) => rule
        .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("'Name' must not be empty.")
        .Must(n => n is null || n.Trim().Length <= ReadingLimits.MaxNameLength).WithMessage($"'Name' must have at most {ReadingLimits.MaxNameLength} characters.");
}
