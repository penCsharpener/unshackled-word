using FluentValidation;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>Reference and text of a note. Whether the page lies in the book is not checked: that is a hint of the page, not an error.</summary>
public sealed class SaveBookNoteRequestValidator : AbstractValidator<SaveBookNoteRequest>
{
    public SaveBookNoteRequestValidator()
    {
        RuleFor(x => x.FromPage).Must(page => page is null or (>= 1 and <= LibraryRules.MaxPage)).WithErrorCode(LibraryErrorCodes.Page);
        RuleFor(x => x.ToPage)
            .Must((note, to) => to is null || (note.FromPage is { } from && to > from && to <= LibraryRules.MaxPage))
            .WithErrorCode(LibraryErrorCodes.ToPage);
        RuleFor(x => x.Line)
            .Must((note, line) => line is null || (note.FromPage is not null && line is >= 1 and <= BookNoteRules.MaxLine))
            .WithErrorCode(LibraryErrorCodes.Line);
        RuleFor(x => x.BodyMarkdown)
            .Must(body => !string.IsNullOrWhiteSpace(CleanBody(body)) && CleanBody(body).Length <= BookNoteRules.MaxBody)
            .WithErrorCode(LibraryErrorCodes.Body);
    }

    /// <summary>What is stored: without NUL, which Postgres cannot store, and with LF line ends. Not trimmed, leading spaces mean something in Markdown.</summary>
    public static string CleanBody(string? body) => body?.Replace("\0", string.Empty).Replace("\r\n", "\n").Replace('\r', '\n') ?? string.Empty;
}

public sealed class CreateBookNoteRequestValidator : AbstractValidator<CreateBookNoteRequest>
{
    public CreateBookNoteRequestValidator()
    {
        RuleFor(x => x.BookId).NotNull().WithErrorCode(LibraryErrorCodes.UnknownBook);
        Include(new SaveBookNoteRequestValidator());
    }
}

public sealed class UpdateBookNoteRequestValidator : AbstractValidator<UpdateBookNoteRequest>
{
    public UpdateBookNoteRequestValidator()
    {
        RuleFor(x => x.UpdatedAt).NotNull().WithErrorCode(LibraryErrorCodes.UpdatedAt);
        Include(new SaveBookNoteRequestValidator());
    }
}
