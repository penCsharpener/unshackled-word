using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Notes.Books;

/// <summary>The books with own notes (roadmap 0047.13).</summary>
[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<BooksWithNotesResponse>
{
    private readonly BookNoteService _service;

    public Endpoint(BookNoteService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("books");
        Group<BookNotesRouteGroupConfig>();
        Description(b => b.Produces<BooksWithNotesResponse>(200));
        Summary(s => s.Summary = "Books with own notes and how many, by title.");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        await Send.OkAsync(await _service.ListBooksAsync(LibraryHttp.Caller(User).UserId, ct), ct);
    }
}
