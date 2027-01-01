using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.ByIsbn;

/// <summary>The book that holds an ISBN, for the hint in the form (roadmap 0047.2).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<BookIsbnRequest, object>
{
    private readonly BookService _service;

    public Endpoint(BookService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("books/by-isbn/{isbn}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<BookResponse>(200).Produces<LibraryProblem>(400).Produces<LibraryProblem>(404));
        Summary(s =>
        {
            s.Summary = "The book with this ISBN-10 or ISBN-13.";
            s[400] = "`isbnFormat` or `isbnCheckDigit`.";
            s[404] = "`notFound`.";
        });
    }

    public override async Task HandleAsync(BookIsbnRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.GetByIsbnAsync(LibraryHttp.Caller(User), req.Isbn, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
