using FluentValidation.Results;
using UnshackledWord.Application.Features.Notes;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>Notes on library books (roadmap 0047.13), seen by their author only. Somebody else's note is answered like one that does not exist.</summary>
public sealed class BookNoteService
{
    private static readonly CreateBookNoteRequestValidator CreateValidator = new();
    private static readonly UpdateBookNoteRequestValidator UpdateValidator = new();

    private readonly IBookNoteRepository _repository;

    public BookNoteService(IBookNoteRepository repository)
    {
        _repository = repository;
    }

    /// <summary>Empty for a book without own notes, also when the book does not exist (any more).</summary>
    public async Task<LibraryOutcome<BookNoteListResponse>> ListAsync(int userId, int? bookId, CancellationToken token = default)
    {
        if (bookId is not { } id) return LibraryOutcome<BookNoteListResponse>.Refused(LibraryStatus.Invalid, LibraryErrorCodes.UnknownBook);

        var notes = await _repository.ListAsync(userId, id, token);

        return LibraryOutcome<BookNoteListResponse>.Ok(new BookNoteListResponse(notes.Select(ToResponse).ToList()));
    }

    public async Task<BooksWithNotesResponse> ListBooksAsync(int userId, CancellationToken token = default) =>
        new(await _repository.ListBooksAsync(userId, token));

    public async Task<LibraryOutcome<BookNoteResponse>> CreateAsync(int userId, CreateBookNoteRequest request, CancellationToken token = default)
    {
        if (Refusal(await CreateValidator.ValidateAsync(request, token)) is { } refused) return refused;

        return Written(await _repository.CreateAsync(userId, request.BookId!.Value, Data(request), token));
    }

    public async Task<LibraryOutcome<BookNoteResponse>> UpdateAsync(int userId, UpdateBookNoteRequest request, CancellationToken token = default)
    {
        if (Refusal(await UpdateValidator.ValidateAsync(request, token)) is { } refused) return refused;

        return Written(await _repository.UpdateAsync(userId, request.Id, Data(request), request.UpdatedAt!.Value, token));
    }

    public async Task<LibraryOutcome<BookNoteResponse>> DeleteAsync(int userId, Guid id, CancellationToken token = default) =>
        await _repository.DeleteAsync(userId, id, token)
            ? LibraryOutcome<BookNoteResponse>.Ok(null)
            : LibraryOutcome<BookNoteResponse>.Refused(LibraryStatus.NotFound, LibraryErrorCodes.NotFound);

    private static BookNoteData Data(SaveBookNoteRequest request) =>
        new(request.FromPage, request.ToPage, request.Line, SaveBookNoteRequestValidator.CleanBody(request.BodyMarkdown));

    private static BookNoteResponse ToResponse(StoredBookNote note) => new(note.Id, note.BookId, note.Data.FromPage, note.Data.ToPage, note.Data.Line,
        note.Data.BodyMarkdown, NoteBodyLinker.Link(note.Data.BodyMarkdown), note.CreatedAt, note.UpdatedAt);

    private static LibraryOutcome<BookNoteResponse>? Refusal(ValidationResult result) => result.IsValid
        ? null
        : LibraryOutcome<BookNoteResponse>.Refused(LibraryStatus.Invalid, result.Errors[0].ErrorCode);

    private static LibraryOutcome<BookNoteResponse> Written(BookNoteWrite write) => write.Status switch
    {
        BookNoteWriteStatus.Ok => LibraryOutcome<BookNoteResponse>.Ok(ToResponse(write.Note!)),
        BookNoteWriteStatus.NotFound => LibraryOutcome<BookNoteResponse>.Refused(LibraryStatus.NotFound, LibraryErrorCodes.NotFound),
        BookNoteWriteStatus.UnknownBook => LibraryOutcome<BookNoteResponse>.Refused(LibraryStatus.Invalid, LibraryErrorCodes.UnknownBook),
        BookNoteWriteStatus.TooMany => LibraryOutcome<BookNoteResponse>.Refused(LibraryStatus.Conflict, LibraryErrorCodes.TooManyNotes),
        BookNoteWriteStatus.Changed => LibraryOutcome<BookNoteResponse>.Refused(LibraryStatus.Conflict, LibraryErrorCodes.NoteChanged),
        _ => throw new InvalidOperationException($"Unknown result: {write.Status}."),
    };
}
