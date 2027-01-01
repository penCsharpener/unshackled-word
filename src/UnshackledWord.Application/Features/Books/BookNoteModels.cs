namespace UnshackledWord.Application.Features.Books;

public static class BookNoteRules
{
    public const int MaxLine = 200;
    public const int MaxBody = 20_000;

    /// <summary>Per user and book, checked when a note is written; a merge of books may exceed it.</summary>
    public const int MaxNotesPerBook = 500;
}

/// <summary>Reference and text of a note, validated.</summary>
public sealed record BookNoteData(int? FromPage, int? ToPage, int? Line, string BodyMarkdown)
{
    /// <summary>Without the text: it is private and stays out of logs and error messages.</summary>
    public override string ToString() => $"{nameof(BookNoteData)} ({BodyMarkdown.Length} characters)";
}

public sealed record StoredBookNote(Guid Id, int BookId, BookNoteData Data, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public enum BookNoteWriteStatus
{
    Ok,
    NotFound,
    UnknownBook,

    /// <summary>The user has <see cref="BookNoteRules.MaxNotesPerBook"/> notes on the book.</summary>
    TooMany,

    /// <summary>The stored note is not the one the change started from.</summary>
    Changed,
}

/// <param name="Note">The stored note after a create or update.</param>
public sealed record BookNoteWrite(BookNoteWriteStatus Status, StoredBookNote? Note = null);
