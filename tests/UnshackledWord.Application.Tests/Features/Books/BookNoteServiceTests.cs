using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Tests.Features.Books;

/// <summary>Roadmap 0047.13: the checks of a note and how the results of the repository are answered.</summary>
public class BookNoteServiceTests
{
    private static readonly Guid Id = Guid.NewGuid();

    private readonly IBookNoteRepository _repository = Substitute.For<IBookNoteRepository>();
    private readonly BookNoteService _service;

    public BookNoteServiceTests()
    {
        var ok = new BookNoteWrite(BookNoteWriteStatus.Ok, Note("Text"));
        _repository.CreateAsync(default, default, default!, default).ReturnsForAnyArgs(ok);
        _repository.UpdateAsync(default, default, default!, default, default).ReturnsForAnyArgs(ok);
        _service = new BookNoteService(_repository);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static StoredBookNote Note(string body) =>
        new(Id, 7, new BookNoteData(34, 36, 12, body), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1));

    private static UpdateBookNoteRequest Change(int? from = null, int? to = null, int? line = null, string? body = "Text") =>
        new() { Id = Id, FromPage = from, ToPage = to, Line = line, BodyMarkdown = body, UpdatedAt = DateTimeOffset.UnixEpoch };

    public static TheoryData<int?, int?, int?, string?> References => new()
    {
        { null, null, null, null },
        { 1, null, null, null },
        { 10_000, null, 200, null },
        { 9_999, 10_000, 1, null },
        { 0, null, null, LibraryErrorCodes.Page },
        { -1, null, null, LibraryErrorCodes.Page },
        { 10_001, null, null, LibraryErrorCodes.Page },
        { null, 5, null, LibraryErrorCodes.ToPage },
        { 5, 5, null, LibraryErrorCodes.ToPage },
        { 5, 4, null, LibraryErrorCodes.ToPage },
        { 5, 10_001, null, LibraryErrorCodes.ToPage },
        { null, null, 1, LibraryErrorCodes.Line },
        { 5, null, 0, LibraryErrorCodes.Line },
        { 5, null, 201, LibraryErrorCodes.Line },
    };

    [Theory]
    [MemberData(nameof(References))]
    public async Task The_reference_is_checked_for_new_and_changed_notes(int? from, int? to, int? line, string? code)
    {
        var created = await _service.CreateAsync(5,
            new CreateBookNoteRequest { BookId = 7, FromPage = from, ToPage = to, Line = line, BodyMarkdown = "Text" }, Ct);
        var changed = await _service.UpdateAsync(5, Change(from, to, line), Ct);

        created.Problem?.Code.ShouldBe(code);
        changed.Problem?.Code.ShouldBe(code);
        var expected = code is null ? LibraryStatus.Ok : LibraryStatus.Invalid;
        (created.Status, changed.Status).ShouldBe((expected, expected));
        _repository.ReceivedCalls().Count().ShouldBe(code is null ? 2 : 0);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData(" \n\t ", false)]
    [InlineData("\0", false)]
    [InlineData("x", true)]
    public async Task A_note_needs_text(string? body, bool valid)
    {
        var outcome = await _service.UpdateAsync(5, Change(body: body), Ct);

        outcome.Problem?.Code.ShouldBe(LibraryErrorCodes.Body);
        (outcome.Status == LibraryStatus.Ok).ShouldBe(valid);
    }

    [Fact]
    public async Task The_length_is_measured_as_stored()
    {
        (await _service.UpdateAsync(5, Change(body: new string('a', 19_999) + "\r\n\0"), Ct)).Status.ShouldBe(LibraryStatus.Ok);
        (await _service.UpdateAsync(5, Change(body: new string('a', 20_001)), Ct)).Problem!.Code.ShouldBe(LibraryErrorCodes.Body);
    }

    [Fact]
    public async Task The_text_is_stored_untrimmed_with_lf()
    {
        await _service.UpdateAsync(5, Change(1, 2, 3, "    code\r\nb\rc\0 "), Ct);

        await _repository.Received(1).UpdateAsync(5, Id, new BookNoteData(1, 2, 3, "    code\nb\nc "), DateTimeOffset.UnixEpoch, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Missing_book_and_missing_time_of_the_loaded_note_are_refused()
    {
        (await _service.CreateAsync(5, new CreateBookNoteRequest { BodyMarkdown = "Text" }, Ct)).Problem!.Code.ShouldBe(LibraryErrorCodes.UnknownBook);
        (await _service.ListAsync(5, null, Ct)).Problem!.Code.ShouldBe(LibraryErrorCodes.UnknownBook);
        var change = Change();
        change.UpdatedAt = null;
        (await _service.UpdateAsync(5, change, Ct)).Problem!.Code.ShouldBe(LibraryErrorCodes.UpdatedAt);
        _repository.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(BookNoteWriteStatus.NotFound, LibraryStatus.NotFound, LibraryErrorCodes.NotFound)]
    [InlineData(BookNoteWriteStatus.UnknownBook, LibraryStatus.Invalid, LibraryErrorCodes.UnknownBook)]
    [InlineData(BookNoteWriteStatus.TooMany, LibraryStatus.Conflict, LibraryErrorCodes.TooManyNotes)]
    [InlineData(BookNoteWriteStatus.Changed, LibraryStatus.Conflict, LibraryErrorCodes.NoteChanged)]
    public async Task A_refused_write_has_a_code(BookNoteWriteStatus result, LibraryStatus status, string code)
    {
        _repository.UpdateAsync(default, default, default!, default, default).ReturnsForAnyArgs(new BookNoteWrite(result));

        var outcome = await _service.UpdateAsync(5, Change(), Ct);

        (outcome.Status, outcome.Problem!.Code, outcome.Response).ShouldBe((status, code, null));
    }

    [Fact]
    public async Task The_list_has_the_text_as_written_and_with_links()
    {
        _repository.ListAsync(5, 7, Arg.Any<CancellationToken>()).Returns([Note("Vergleiche Röm 8,28.")]);

        var note = (await _service.ListAsync(5, 7, Ct)).Response!.Notes.Single();

        (note.Id, note.BookId, note.FromPage, note.ToPage, note.Line).ShouldBe((Id, 7, 34, 36, 12));
        note.BodyMarkdown.ShouldBe("Vergleiche Röm 8,28.");
        note.BodyLinked.ShouldContain("[Röm 8,28](/bible/45/8");
        note.UpdatedAt.ShouldBe(DateTimeOffset.UnixEpoch.AddDays(1));
    }

    [Fact]
    public void The_text_of_a_note_is_not_in_its_description_for_logs() =>
        new BookNoteWrite(BookNoteWriteStatus.Ok, Note("Geheim")).ToString().ShouldNotContain("Geheim");
}
