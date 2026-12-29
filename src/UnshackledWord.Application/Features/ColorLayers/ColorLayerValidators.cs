using FluentValidation;
using UnshackledWord.Domain.Models.BibleStructure;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Application.Features.ColorLayers;

public sealed class CreateColorLayerRequestValidator : AbstractValidator<CreateColorLayerRequest>
{
    public CreateColorLayerRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(ColorLayerLimits.LayerName);
        RuleFor(x => x.Description).MaximumLength(ColorLayerLimits.LayerDescription);
        RuleFor(x => x.Cc0).Equal(true).WithMessage("A layer is public and CC0: confirm with cc0 = true.");
    }
}

public sealed class UpdateColorLayerRequestValidator : AbstractValidator<UpdateColorLayerRequest>
{
    public UpdateColorLayerRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(ColorLayerLimits.LayerName);
        RuleFor(x => x.Description).MaximumLength(ColorLayerLimits.LayerDescription);
    }
}

/// <summary>Hiding needs a reason; showing again may give one for the admin log.</summary>
public sealed class SetColorLayerHiddenRequestValidator : AbstractValidator<SetColorLayerHiddenRequest>
{
    public SetColorLayerHiddenRequestValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().When(x => x.Hidden).WithMessage("Hiding a layer needs a reason.");
        RuleFor(x => x.Reason).MaximumLength(ColorLayerLimits.HiddenReason);
    }
}

/// <summary>Name, order and marks of a style: at least one mark, only known colours, double quotes only with quotes.</summary>
public sealed class SaveColorStyleRequestValidator : AbstractValidator<SaveColorStyleRequest>
{
    public SaveColorStyleRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(ColorLayerLimits.StyleName);
        RuleFor(x => x.SortOrder).InclusiveBetween(0, short.MaxValue);

        RuleFor(x => x.Background).Must(BeAColor).WithMessage(UnknownColor);
        RuleFor(x => x.Brackets).Must(BeAColor).WithMessage(UnknownColor);
        RuleFor(x => x.Quotes).Must(BeAColor).WithMessage(UnknownColor);
        RuleFor(x => x.Underline).Must(BeAColor).WithMessage(UnknownColor);
        RuleFor(x => x.DottedUnderline).Must(BeAColor).WithMessage(UnknownColor);
        RuleFor(x => x.Box).Must(BeAColor).WithMessage(UnknownColor);
        RuleFor(x => x.Circle).Must(BeAColor).WithMessage(UnknownColor);
        RuleFor(x => x.MarginLine).Must(BeAColor).WithMessage(UnknownColor);

        RuleFor(x => x.QuotesDouble).Equal(false).When(x => x.Quotes is null).WithMessage("quotesDouble needs a colour in quotes.");
        RuleFor(x => x).Must(HaveAMark).WithName("marks").WithMessage("A style needs at least one mark.");
    }

    private static readonly string UnknownColor = "'{PropertyValue}' is not a colour (" + string.Join(", ", ColorNames.All) + ", or #rrggbb in lower case).";

    private static bool BeAColor(string? value) => value is null || ColorNames.IsColor(value);

    private static bool HaveAMark(ColorMarks marks) =>
        marks.Bold || marks.Italic
        || new[] { marks.Background, marks.Brackets, marks.Quotes, marks.Underline, marks.DottedUnderline, marks.Box, marks.Circle, marks.MarginLine }.Any(c => c is not null);
}

public sealed class DeleteColorStyleRequestValidator : AbstractValidator<DeleteColorStyleRequest>
{
    public DeleteColorStyleRequestValidator()
    {
        RuleFor(x => x.WithTags).Equal(false).When(x => x.MoveTo is not null).WithMessage("Give either moveTo or withTags, not both.");
    }
}

public sealed class GetColorChapterRequestValidator : AbstractValidator<GetColorChapterRequest>
{
    public GetColorChapterRequestValidator()
    {
        // An unknown book is no validation error: the endpoint answers 404 for it.
        RuleFor(x => x.Chapter).Must((req, chapter) => ColorChapters.Exists(req.BibleBookId, chapter)).WithMessage(ColorChapters.Unknown);
        RuleFor(x => x.Level).InclusiveBetween(0, 1000);
    }
}

public sealed class ListColorSpansRequestValidator : AbstractValidator<ListColorSpansRequest>
{
    public ListColorSpansRequestValidator()
    {
        RuleFor(x => x.Page).InclusiveBetween(1, ColorLayerLimits.SpansPerLayer);
        RuleFor(x => x.Level).InclusiveBetween(0, 1000);
    }
}

public sealed class CreateColorSpanRequestValidator : AbstractValidator<CreateColorSpanRequest>
{
    public CreateColorSpanRequestValidator()
    {
        RuleFor(x => x.BibleBookId).InclusiveBetween(1, 66);
        RuleFor(x => x.Chapter).Must((req, chapter) => ColorChapters.Exists(req.BibleBookId, chapter)).WithMessage(ColorChapters.Unknown);
        RuleFor(x => x.Level).InclusiveBetween(0, 1000);
        RuleFor(x => x.Verses).NotEmpty();
        RuleForEach(x => x.Verses).Must(v => v is { Positions.Count: > 0, Verse: >= 0 and <= 999 }).WithMessage("Every verse needs positions.");
    }
}

public sealed class UpdateColorSpanRequestValidator : AbstractValidator<UpdateColorSpanRequest>
{
    public UpdateColorSpanRequestValidator()
    {
        RuleFor(x => x.Level).InclusiveBetween(0, 1000);
        RuleFor(x => x.Verses!).NotEmpty().When(x => x.Verses is not null);
        RuleForEach(x => x.Verses).Must(v => v is { Positions.Count: > 0, Verse: >= 0 and <= 999 }).WithMessage("Every verse needs positions.");
    }
}

public sealed class DeleteColorSpanRequestValidator : AbstractValidator<DeleteColorSpanRequest>
{
    public DeleteColorSpanRequestValidator()
    {
        RuleFor(x => x.Level).InclusiveBetween(0, 1000);
    }
}

internal static class ColorChapters
{
    public const string Unknown = "Chapter does not exist in this book.";

    private static readonly Dictionary<int, BibleBook> Books = BibleBook.AllBooks;

    /// <summary>True also for an unknown book, which has its own answer.</summary>
    public static bool Exists(int bibleBookId, int chapter) =>
        !Books.TryGetValue(bibleBookId, out var book) || (chapter >= 1 && chapter <= book.VersesPerChapterHeb.Length);
}
