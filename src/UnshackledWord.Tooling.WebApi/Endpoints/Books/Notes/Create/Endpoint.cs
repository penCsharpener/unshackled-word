using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Notes.Create;

/// <summary>Writes a note on a book (roadmap 0047.13).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<CreateBookNoteRequest, object>
{
    private readonly BookNoteService _service;

    public Endpoint(BookNoteService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("");
        Group<BookNotesRouteGroupConfig>();
        Description(b => b.Produces<BookNoteResponse>(201).Produces<LibraryProblem>(400).Produces<LibraryProblem>(409));
        Summary(s =>
        {
            s.Summary = "Writes a note on a book, with or without a page.";
            s[400] = "A field is invalid or the book does not exist; `code` names it.";
            s[409] = "`tooManyNotes`: the caller has 500 notes on the book.";
        });
    }

    public override async Task HandleAsync(CreateBookNoteRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.CreateAsync(LibraryHttp.Caller(User).UserId, req, ct);
        var status = outcome.Status == LibraryStatus.Ok ? StatusCodes.Status201Created : LibraryHttp.StatusCode(outcome.Status);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, status, ct);
    }
}
