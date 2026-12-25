using FluentValidation;
using UnshackledWord.Domain.Models.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Application.Features.PrintLayouts;

/// <summary>Codes of <see cref="PrintLayoutProblem.Code"/>.</summary>
public static class PrintLayoutErrorCodes
{
    public const string Name = "name";
    public const string PageRange = "pageRange";
    public const string ColumnsPerPage = "columnsPerPage";
    public const string LinesPerColumn = "linesPerColumn";
    public const string ColumnWidth = "columnWidth";
    public const string BookStart = "bookStart";
    public const string VerseChapters = "verseChapters";
    public const string TooManyIsbns = "tooManyIsbns";
    public const string IsbnFormat = "isbnFormat";
    public const string IsbnCheckDigit = "isbnCheckDigit";
    public const string IsbnInUse = "isbnInUse";
    public const string NotFound = "notFound";
    public const string NotAllowed = "notAllowed";
    public const string PageOutOfRange = "pageOutOfRange";
    public const string Column = "column";
    public const string UnknownWord = "unknownWord";
    public const string ColumnOrder = "columnOrder";
    public const string FirstColumn = "firstColumn";
    public const string BreakDuplicate = "breakDuplicate";
    public const string BreakOutsidePage = "breakOutsidePage";
    public const string EmptyLines = "emptyLines";
    public const string LineCount = "lineCount";
    public const string Stale = "stale";
    public const string RecordedPagesOutside = "recordedPagesOutside";
    public const string NotPending = "notPending";
    public const string LayoutNotAccepted = "layoutNotAccepted";
    public const string LayoutRejected = "layoutRejected";
    public const string TooManyProposals = "tooManyProposals";
    public const string TooManyProposedLayouts = "tooManyProposedLayouts";
    public const string Reason = "reason";
}

/// <summary>
/// Fields of an edition other than the ISBNs. Run by <see cref="PrintLayoutService"/>, not by the endpoint, so that a refusal carries a
/// <see cref="PrintLayoutProblem.Code"/>.
/// </summary>
public sealed class SavePrintLayoutRequestValidator : AbstractValidator<SavePrintLayoutRequest>
{
    public SavePrintLayoutRequestValidator()
    {
        RuleFor(x => x.Name)
            .Must(name => name?.Trim() is { Length: > 0 and <= PrintLayoutRules.MaxNameLength })
            .WithErrorCode(PrintLayoutErrorCodes.Name)
            .WithMessage($"The name must have 1 to {PrintLayoutRules.MaxNameLength} characters.");
        RuleFor(x => x.FirstPage)
            .Must((req, first) => first >= 1 && req.LastPage >= first && req.LastPage <= PrintLayoutRules.MaxPage)
            .WithErrorCode(PrintLayoutErrorCodes.PageRange)
            .WithMessage($"The pages must run from 1 or more to a later or equal page of at most {PrintLayoutRules.MaxPage}.");
        RuleFor(x => x.ColumnsPerPage)
            .InclusiveBetween(1, 2)
            .WithErrorCode(PrintLayoutErrorCodes.ColumnsPerPage)
            .WithMessage("A page has 1 or 2 columns.");
        RuleFor(x => x.LinesPerColumn)
            .InclusiveBetween(PrintLayoutRules.MinLinesPerColumn, PrintLayoutRules.MaxLinesPerColumn)
            .WithErrorCode(PrintLayoutErrorCodes.LinesPerColumn)
            .WithMessage($"A column has {PrintLayoutRules.MinLinesPerColumn} to {PrintLayoutRules.MaxLinesPerColumn} lines.");
        RuleFor(x => x.ColumnWidthEm)
            .Must(width => width is >= PrintLayoutRules.MinColumnWidthEm and <= PrintLayoutRules.MaxColumnWidthEm && decimal.Round(width, 1) == width)
            .WithErrorCode(PrintLayoutErrorCodes.ColumnWidth)
            .WithMessage($"The column width is {PrintLayoutRules.MinColumnWidthEm} to {PrintLayoutRules.MaxColumnWidthEm} em with at most one decimal.");
        RuleFor(x => x.BookStart)
            .Must(start => start is null || PrintLayoutBookStarts.All.Contains(start))
            .WithErrorCode(PrintLayoutErrorCodes.BookStart)
            .WithMessage("bookStart must be 'continuous', 'newPage', 'newLeftPage' or 'newRightPage'.");
        RuleFor(x => x.VersePerLineChapters)
            .Must(chapters => PrintChapterRanges.TryNormalize(chapters, out _))
            .WithErrorCode(PrintLayoutErrorCodes.VerseChapters)
            .WithMessage("versePerLineChapters must be ranges of book * 1000 + chapter within one Bible book, separated by spaces.");
        RuleFor(x => x.Isbns)
            .Must(isbns => isbns is null || isbns.Count <= PrintLayoutRules.MaxIsbns)
            .WithErrorCode(PrintLayoutErrorCodes.TooManyIsbns)
            .WithMessage($"An edition takes at most {PrintLayoutRules.MaxIsbns} ISBNs.");
    }
}
