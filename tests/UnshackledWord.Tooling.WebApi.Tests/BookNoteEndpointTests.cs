using System.Security.Claims;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Shouldly;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using Xunit;
using CreateNote = UnshackledWord.Tooling.WebApi.Endpoints.Books.Notes.Create.Endpoint;
using DeleteNote = UnshackledWord.Tooling.WebApi.Endpoints.Books.Notes.Delete.Endpoint;
using ListBooks = UnshackledWord.Tooling.WebApi.Endpoints.Books.Notes.Books.Endpoint;
using ListNotes = UnshackledWord.Tooling.WebApi.Endpoints.Books.Notes.List.Endpoint;
using Markdown = UnshackledWord.Tooling.WebApi.Endpoints.Books.Notes.Markdown.Endpoint;
using UpdateNote = UnshackledWord.Tooling.WebApi.Endpoints.Books.Notes.Update.Endpoint;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0047.13: how the endpoints of the notes on books answer. The login is covered by <see cref="LibraryEndpointTests"/>.</summary>
public class BookNoteEndpointTests
{
    private static readonly Guid Id = Guid.NewGuid();

    private readonly IBookNoteRepository _repository = Substitute.For<IBookNoteRepository>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Action<DefaultHttpContext> As(string? role) => context =>
    {
        List<Claim> claims = [new(ClaimTypes.NameIdentifier, "5")];
        if (role is not null) claims.Add(new Claim(ClaimTypes.Role, role));
        context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test", ClaimTypes.Name, ClaimTypes.Role));
    };

    private BookNoteService Notes() => new(_repository);

    private static UpdateBookNoteRequest Change() => new() { Id = Id, BodyMarkdown = "Text", UpdatedAt = DateTimeOffset.UnixEpoch };

    private static BookNoteWrite Write(BookNoteWriteStatus status) => new(status, status == BookNoteWriteStatus.Ok
        ? new StoredBookNote(Id, 7, new BookNoteData(null, null, null, "Text"), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch)
        : null);

    /// <summary>No view for maintainers: the repository is asked for the caller's own notes only.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(AppRoles.Maintainer)]
    [InlineData(AppRoles.Admin)]
    public async Task Everybody_asks_for_the_own_notes_only_and_a_foreign_one_is_404(string? role)
    {
        _repository.UpdateAsync(default, default, default!, default, default).ReturnsForAnyArgs(Write(BookNoteWriteStatus.NotFound));
        _repository.ListAsync(default, default, default).ReturnsForAnyArgs([]);
        _repository.ListBooksAsync(default, default).ReturnsForAnyArgs([]);
        var list = Factory.Create<ListNotes>(As(role), Notes());
        var books = Factory.Create<ListBooks>(As(role), Notes());
        var update = Factory.Create<UpdateNote>(As(role), Notes());
        var delete = Factory.Create<DeleteNote>(As(role), Notes());

        await list.HandleAsync(new ListBookNotesRequest { BookId = 7 }, Ct);
        await books.HandleAsync(Ct);
        await update.HandleAsync(Change(), Ct);
        await delete.HandleAsync(new BookNoteIdRequest { Id = Id }, Ct);

        list.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        list.HttpContext.Response.Headers.CacheControl.ToString().ShouldBe("private, no-store");
        books.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        update.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
        delete.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
        await _repository.Received(1).ListAsync(5, 7, Arg.Any<CancellationToken>());
        await _repository.Received(1).ListBooksAsync(5, Arg.Any<CancellationToken>());
        await _repository.Received(1).UpdateAsync(5, Id, Arg.Any<BookNoteData>(), DateTimeOffset.UnixEpoch, Arg.Any<CancellationToken>());
        await _repository.Received(1).DeleteAsync(5, Id, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(BookNoteWriteStatus.Ok, 201)]
    [InlineData(BookNoteWriteStatus.UnknownBook, 400)]
    [InlineData(BookNoteWriteStatus.TooMany, 409)]
    public async Task A_new_note_gets_its_status(BookNoteWriteStatus result, int expected)
    {
        _repository.CreateAsync(default, default, default!, default).ReturnsForAnyArgs(Write(result));
        var endpoint = Factory.Create<CreateNote>(As(null), Notes());

        await endpoint.HandleAsync(new CreateBookNoteRequest { BookId = 7, BodyMarkdown = "Text" }, Ct);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(expected);
    }

    [Theory]
    [InlineData(BookNoteWriteStatus.Ok, 200)]
    [InlineData(BookNoteWriteStatus.Changed, 409)]
    public async Task A_changed_note_gets_its_status(BookNoteWriteStatus result, int expected)
    {
        _repository.UpdateAsync(default, default, default!, default, default).ReturnsForAnyArgs(Write(result));
        var endpoint = Factory.Create<UpdateNote>(As(null), Notes());

        await endpoint.HandleAsync(Change(), Ct);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(expected);
    }

    [Fact]
    public async Task A_list_without_book_is_400_and_a_deleted_note_204()
    {
        _repository.DeleteAsync(default, default, default).ReturnsForAnyArgs(true);
        var list = Factory.Create<ListNotes>(As(null), Notes());
        var delete = Factory.Create<DeleteNote>(As(null), Notes());

        await list.HandleAsync(new ListBookNotesRequest(), Ct);
        await delete.HandleAsync(new BookNoteIdRequest { Id = Id }, Ct);

        list.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
        delete.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status204NoContent);
    }

    [Fact]
    public async Task The_download_is_a_markdown_file_with_a_safe_name()
    {
        var library = Substitute.For<ILibraryRepository>();
        library.GetBookAsync(default, default).ReturnsForAnyArgs(new LibraryBook(7,
            new BookData("Über \"Maß\"", null, [1], null, 1, 10, null, null, null, []), [new LibraryAuthorName(1, "L", null, null)], null, 5));
        _repository.ListAsync(5, 7, default).ReturnsForAnyArgs([new StoredBookNote(Id, 7, new BookNoteData(null, null, null, "Text"),
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch)]);
        var endpoint = Factory.Create<Markdown>(context =>
        {
            As(null)(context);
            context.Response.Body = new MemoryStream();
        }, new BookNoteDownloadService(library, _repository));

        await endpoint.HandleAsync(new BookNotesMarkdownRequest { BookId = 7 }, Ct);

        var response = endpoint.HttpContext.Response;
        response.ContentType.ShouldBe("text/markdown; charset=utf-8");
        response.Headers.CacheControl.ToString().ShouldBe("private, no-store");
        response.Headers.ContentDisposition.ToString().ShouldStartWith("attachment; filename=notizen-ueber-mass.md");
    }
}
