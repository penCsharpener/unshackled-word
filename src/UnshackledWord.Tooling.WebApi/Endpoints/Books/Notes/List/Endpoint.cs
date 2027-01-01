using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Notes.List;

/// <summary>The own notes on one book (roadmap 0047.13).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ListBookNotesRequest, object>
{
    private readonly BookNoteService _service;

    public Endpoint(BookNoteService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("");
        Group<BookNotesRouteGroupConfig>();
        Description(b => b.Produces<BookNoteListResponse>(200).Produces<LibraryProblem>(400));
        Summary(s => s.Summary = "Own notes on the book `bookId`: without a page first, then by page, line, last page and creation.");
    }

    public override async Task HandleAsync(ListBookNotesRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.ListAsync(LibraryHttp.Caller(User).UserId, req.BookId, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
