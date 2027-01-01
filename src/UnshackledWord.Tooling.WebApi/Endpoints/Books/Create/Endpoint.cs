using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Create;

/// <summary>Adds a book; every signed-in user may (roadmap 0047.2).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<SaveBookRequest, object>
{
    private readonly BookService _service;

    public Endpoint(BookService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("books");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<BookResponse>(201).Produces<LibraryProblem>(400).Produces<LibraryProblem>(409));
        Summary(s =>
        {
            s.Summary = "Adds a book with its authors and ISBNs.";
            s[400] = "A field is invalid; `code` names it.";
            s[409] = "`isbnInUse`: an ISBN belongs to another book, named in `book`.";
        });
    }

    public override async Task HandleAsync(SaveBookRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.CreateAsync(LibraryHttp.Caller(User), req, ct);
        var status = outcome.Status == LibraryStatus.Ok ? StatusCodes.Status201Created : LibraryHttp.StatusCode(outcome.Status);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, status, ct);
    }
}
