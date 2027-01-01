using FluentValidation;
using UnshackledWord.Domain.Models.Publications;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>Codes of <see cref="LibraryProblem.Code"/>.</summary>
public static class LibraryErrorCodes
{
    public const string Title = "title";
    public const string Subtitle = "subtitle";
    public const string Authors = "authors";
    public const string DuplicateAuthor = "duplicateAuthor";
    public const string Pages = "pages";
    public const string Year = "year";
    public const string Edition = "edition";
    public const string Description = "description";
    public const string TooManyIsbns = "tooManyIsbns";
    public const string IsbnFormat = "isbnFormat";
    public const string IsbnCheckDigit = "isbnCheckDigit";
    public const string IsbnInUse = "isbnInUse";
    public const string LastName = "lastName";
    public const string FirstName = "firstName";
    public const string Note = "note";
    public const string Name = "name";
    public const string Place = "place";
    public const string UnknownAuthor = "unknownAuthor";
    public const string UnknownPublisher = "unknownPublisher";
    public const string AuthorExists = "authorExists";
    public const string PublisherExists = "publisherExists";
    public const string InUse = "inUse";
    public const string SameEntry = "sameEntry";
    public const string PagesDiffer = "pagesDiffer";
    public const string BothReading = "bothReading";
    public const string NotFound = "notFound";
    public const string NotAllowed = "notAllowed";
    public const string State = "state";
    public const string TimeZone = "timeZone";
    public const string UnknownBook = "unknownBook";
    public const string OpenReadingExists = "openReadingExists";
    public const string ReadingClosed = "readingClosed";
    public const string ReadOn = "readOn";
    public const string DueDate = "dueDate";
    public const string Books = "books";
    public const string DuplicateBook = "duplicateBook";
    public const string GoalClosed = "goalClosed";
    public const string Page = "page";
    public const string ToPage = "toPage";
    public const string Line = "line";
    public const string Body = "body";
    public const string UpdatedAt = "updatedAt";
    public const string TooManyNotes = "tooManyNotes";
    public const string NoteChanged = "noteChanged";
    public const string FileTooLarge = "fileTooLarge";
    public const string FileFormat = "fileFormat";
    public const string FileVersion = "fileVersion";
    public const string TooManyBooks = "tooManyBooks";

    /// <summary>An import was asked for without <c>preview=true</c> or <c>preview=false</c>.</summary>
    public const string Preview = "preview";

    // the other limits of the file of a user's own data; notes use TooManyNotes
    public const string TooManyReadings = "tooManyReadings";
    public const string TooManyEntries = "tooManyEntries";
    public const string TooManyGoals = "tooManyGoals";
    public const string TooManyNewBooks = "tooManyNewBooks";

    /// <summary>A book in a file that is not an object with fields of the right kind.</summary>
    public const string Format = "format";
}

/// <summary>Trimming of the texts of a request; the validators measure what is stored.</summary>
public static class LibraryText
{
    /// <summary>Trimmed and without NUL, which Postgres cannot store; null if nothing is left.</summary>
    public static string? Clean(string? value) => value?.Replace("\0", string.Empty).Trim() is { Length: > 0 } text ? text : null;

    public static bool Required(string? value, int max) => Clean(value) is { } text && text.Length <= max;

    public static bool Optional(string? value, int max) => Clean(value) is not { } text || text.Length <= max;
}

/// <summary>Fields of a book other than the ISBNs. Run by <see cref="BookService"/>, not by the endpoint, so that a refusal carries a code.</summary>
public sealed class SaveBookRequestValidator : AbstractValidator<SaveBookRequest>
{
    public SaveBookRequestValidator(TimeProvider time)
    {
        RuleFor(x => x.Title)
            .Must(title => LibraryText.Required(title, LibraryRules.MaxTitleLength))
            .WithErrorCode(LibraryErrorCodes.Title);
        RuleFor(x => x.Subtitle)
            .Must(subtitle => LibraryText.Optional(subtitle, LibraryRules.MaxTitleLength))
            .WithErrorCode(LibraryErrorCodes.Subtitle);
        RuleFor(x => x.AuthorIds)
            .Must(ids => ids is { Count: > 0 and <= LibraryRules.MaxAuthors })
            .WithErrorCode(LibraryErrorCodes.Authors);
        RuleFor(x => x.AuthorIds)
            .Must(ids => ids is null || ids.Distinct().Count() == ids.Count)
            .WithErrorCode(LibraryErrorCodes.DuplicateAuthor);
        RuleFor(x => x.FirstPage)
            .Must((req, first) => first >= 1 && req.LastPage >= first && req.LastPage <= LibraryRules.MaxPage)
            .WithErrorCode(LibraryErrorCodes.Pages);
        RuleFor(x => x.Year)
            .Must(year => year is null || (year >= LibraryRules.MinYear && year <= time.GetUtcNow().Year + 1))
            .WithErrorCode(LibraryErrorCodes.Year);
        RuleFor(x => x.Edition)
            .Must(edition => LibraryText.Optional(edition, LibraryRules.MaxEditionLength))
            .WithErrorCode(LibraryErrorCodes.Edition);
        RuleFor(x => x.Description)
            .Must(description => LibraryText.Optional(description, LibraryRules.MaxDescriptionLength))
            .WithErrorCode(LibraryErrorCodes.Description);
        RuleFor(x => x.Isbns)
            .Must(isbns => isbns is null || isbns.Count(i => !string.IsNullOrWhiteSpace(i)) <= LibraryRules.MaxIsbns)
            .WithErrorCode(LibraryErrorCodes.TooManyIsbns);
    }
}

public sealed class SaveAuthorRequestValidator : AbstractValidator<SaveAuthorRequest>
{
    public SaveAuthorRequestValidator()
    {
        RuleFor(x => x.LastName)
            .Must(name => LibraryText.Required(name, LibraryRules.MaxPersonNameLength))
            .WithErrorCode(LibraryErrorCodes.LastName);
        RuleFor(x => x.FirstName)
            .Must(name => LibraryText.Optional(name, LibraryRules.MaxPersonNameLength))
            .WithErrorCode(LibraryErrorCodes.FirstName);
        RuleFor(x => x.Note)
            .Must(note => LibraryText.Optional(note, LibraryRules.MaxNoteLength))
            .WithErrorCode(LibraryErrorCodes.Note);
    }
}

public sealed class SavePublisherRequestValidator : AbstractValidator<SavePublisherRequest>
{
    public SavePublisherRequestValidator()
    {
        RuleFor(x => x.Name)
            .Must(name => LibraryText.Required(name, LibraryRules.MaxPublisherNameLength))
            .WithErrorCode(LibraryErrorCodes.Name);
        RuleFor(x => x.Place)
            .Must(place => LibraryText.Optional(place, LibraryRules.MaxPlaceLength))
            .WithErrorCode(LibraryErrorCodes.Place);
    }
}
