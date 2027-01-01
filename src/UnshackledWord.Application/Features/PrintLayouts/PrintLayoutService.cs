using UnshackledWord.Domain.Models.PrintLayouts;
using UnshackledWord.Domain.Models.Publications;
using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Application.Features.PrintLayouts;

public enum PrintLayoutStatus
{
    Ok,
    Invalid,
    Forbidden,
    NotFound,
    Conflict,
}

public sealed record PrintLayoutOutcome(PrintLayoutStatus Status, PrintLayoutResponse? Response = null, PrintLayoutProblem? Problem = null);

/// <summary>
/// Printed editions (roadmap 0040.8): public read of active editions; a maintainer creates them active, any other signed-in user proposed.
/// </summary>
public sealed class PrintLayoutService
{
    private static readonly SavePrintLayoutRequestValidator Validator = new();

    private readonly IPrintLayoutRepository _repository;

    public PrintLayoutService(IPrintLayoutRepository repository)
    {
        _repository = repository;
    }

    public async Task<ListPrintLayoutsResponse> ListAsync(PrintLayoutCaller caller, CancellationToken token = default)
    {
        var layouts = await _repository.ListAsync(caller, token);

        return new ListPrintLayoutsResponse { PrintLayouts = layouts.Select(l => ToResponse(l, caller)).ToList() };
    }

    public async Task<PrintLayoutOutcome> GetAsync(int id, PrintLayoutCaller caller, CancellationToken token = default)
    {
        var layout = await _repository.GetAsync(id, token);

        return layout is not null && caller.CanSee(layout)
            ? new PrintLayoutOutcome(PrintLayoutStatus.Ok, ToResponse(layout, caller))
            : NotFound();
    }

    public async Task<PrintLayoutOutcome> CreateAsync(PrintLayoutCaller caller, SavePrintLayoutRequest request, CancellationToken token = default)
    {
        var (data, problem) = Parse(request);
        if (data is null) return new PrintLayoutOutcome(PrintLayoutStatus.Invalid, Problem: problem);

        var state = caller.IsMaintainer ? PrintLayoutStates.Active : PrintLayoutStates.Proposed;

        return ToOutcome(await _repository.CreateAsync(caller, data with { State = state }, token), caller);
    }

    public async Task<PrintLayoutOutcome> UpdateAsync(int id, PrintLayoutCaller caller, SavePrintLayoutRequest request, CancellationToken token = default)
    {
        // Access first: a caller who may not change the edition learns nothing about their input.
        if (await RefuseChangeAsync(id, caller, token) is { } refused) return refused;

        var (data, problem) = Parse(request);
        if (data is null) return new PrintLayoutOutcome(PrintLayoutStatus.Invalid, Problem: problem);

        return ToOutcome(await _repository.UpdateAsync(id, caller, data, token), caller);
    }

    public async Task<PrintLayoutOutcome> DeleteAsync(int id, PrintLayoutCaller caller, CancellationToken token = default) =>
        await RefuseChangeAsync(id, caller, token) ?? ToOutcome(await _repository.DeleteAsync(id, caller, token), caller);

    private async Task<PrintLayoutOutcome?> RefuseChangeAsync(int id, PrintLayoutCaller caller, CancellationToken token)
    {
        var layout = await _repository.GetAsync(id, token);

        if (layout is null || !caller.CanSee(layout)) return NotFound();

        return caller.CanChange(layout) ? null : Forbidden();
    }

    /// <summary>Validates and normalises the fields of an edition; also used by the seed import (roadmap 0040.14).</summary>
    public static (PrintLayoutData? Data, PrintLayoutProblem? Problem) Parse(SavePrintLayoutRequest request)
    {
        var validation = Validator.Validate(request);
        if (!validation.IsValid)
        {
            var first = validation.Errors[0];
            return (null, new PrintLayoutProblem { Code = first.ErrorCode, Message = first.ErrorMessage });
        }

        var isbns = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var input in request.Isbns ?? [])
        {
            var error = Isbn.TryNormalize(input, out var isbn13);
            if (error != IsbnError.None)
            {
                return (null, new PrintLayoutProblem
                {
                    Code = error == IsbnError.CheckDigit ? PrintLayoutErrorCodes.IsbnCheckDigit : PrintLayoutErrorCodes.IsbnFormat,
                    Message = error == IsbnError.CheckDigit
                        ? $"The check digit of ISBN '{input}' is wrong."
                        : $"'{input}' is not an ISBN: 10 or 13 digits are expected.",
                    Isbn = input ?? string.Empty,
                });
            }

            isbns.Add(isbn13);
        }

        PrintChapterRanges.TryNormalize(request.VersePerLineChapters, out var verseChapters);

        return (new PrintLayoutData(
            request.Name!.Trim(),
            request.FirstPage,
            request.LastPage,
            request.ColumnsPerPage,
            request.LinesPerColumn,
            request.ColumnWidthEm,
            request.VersePerLine,
            request.BookStart ?? PrintLayoutBookStarts.Continuous,
            request.EvenPagesLeft,
            request.OpenEstimatedPages,
            isbns.ToList(),
            ChapterInMargin: request.ChapterInMargin,
            IndentParagraphs: request.IndentParagraphs,
            VersePerLineChapters: verseChapters), null);
    }

    private static PrintLayoutOutcome ToOutcome(PrintLayoutWrite write, PrintLayoutCaller caller) => write.Status switch
    {
        PrintLayoutWriteStatus.Ok => new PrintLayoutOutcome(PrintLayoutStatus.Ok, ToResponse(write.Layout!, caller)),
        PrintLayoutWriteStatus.NotFound => NotFound(),
        PrintLayoutWriteStatus.Forbidden => Forbidden(),
        PrintLayoutWriteStatus.RecordedPagesOutside => new PrintLayoutOutcome(PrintLayoutStatus.Conflict, Problem: new PrintLayoutProblem
        {
            Code = PrintLayoutErrorCodes.RecordedPagesOutside,
            Message = $"{write.PagesOutside} recorded page(s) would not fit the new page range, columns or lines. Clear them first.",
            Pages = write.PagesOutside,
        }),
        PrintLayoutWriteStatus.TooManyProposed => new PrintLayoutOutcome(PrintLayoutStatus.Conflict, Problem: new PrintLayoutProblem
        {
            Code = PrintLayoutErrorCodes.TooManyProposedLayouts,
            Message = $"You already have {PrintLayoutRules.MaxProposedLayouts} proposed editions. Wait for a maintainer or delete one.",
        }),
        _ => IsbnInUse(write.Conflict!, caller),
    };

    private static PrintLayoutOutcome IsbnInUse(PrintLayoutIsbnConflict conflict, PrintLayoutCaller caller)
    {
        // Somebody else's proposed edition must not show through the message.
        var visible = caller.CanSee(conflict.Other) ? conflict.Other : null;

        return new PrintLayoutOutcome(PrintLayoutStatus.Conflict, Problem: new PrintLayoutProblem
        {
            Code = PrintLayoutErrorCodes.IsbnInUse,
            Message = visible is null
                ? $"ISBN {conflict.Isbn13} already belongs to another edition."
                : $"ISBN {conflict.Isbn13} already belongs to the edition '{visible.Data.Name}'.",
            Isbn = conflict.Isbn13,
            PrintLayoutId = visible?.Id,
            PrintLayoutName = visible?.Data.Name,
        });
    }

    private static PrintLayoutOutcome NotFound() => new(PrintLayoutStatus.NotFound,
        Problem: new PrintLayoutProblem { Code = PrintLayoutErrorCodes.NotFound, Message = "The edition does not exist." });

    private static PrintLayoutOutcome Forbidden() => new(PrintLayoutStatus.Forbidden,
        Problem: new PrintLayoutProblem { Code = PrintLayoutErrorCodes.NotAllowed, Message = "Only maintainers, and the author while it is proposed, may change this edition." });

    internal static PrintLayoutResponse ToResponse(PrintLayout layout, PrintLayoutCaller caller) => new()
    {
        Id = layout.Id,
        Name = layout.Data.Name,
        FirstPage = layout.Data.FirstPage,
        LastPage = layout.Data.LastPage,
        ColumnsPerPage = layout.Data.ColumnsPerPage,
        LinesPerColumn = layout.Data.LinesPerColumn,
        ColumnWidthEm = layout.Data.ColumnWidthEm,
        VersePerLine = layout.Data.VersePerLine,
        BookStart = layout.Data.BookStart,
        EvenPagesLeft = layout.Data.EvenPagesLeft,
        OpenEstimatedPages = layout.Data.OpenEstimatedPages,
        ChapterInMargin = layout.Data.ChapterInMargin,
        IndentParagraphs = layout.Data.IndentParagraphs,
        VersePerLineChapters = layout.Data.VersePerLineChapters,
        State = layout.Data.State,
        Isbns = layout.Data.Isbns,
        RecordedPages = layout.RecordedPages,
        UpdatedAt = layout.UpdatedAt,
        Own = caller.Owns(layout) ? true : null,
        Reason = layout.RejectReason,
    };
}
