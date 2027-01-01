using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Update;

/// <summary>Changes a book: its creator and maintainers (roadmap 0047.2).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<UpdateBookRequest, object>
{
    private readonly BookService _service;

    public Endpoint(BookService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Put("books/{id:int}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<BookResponse>(200).Produces<LibraryProblem>(400).Produces<LibraryProblem>(403).Produces<LibraryProblem>(404).Produces<LibraryProblem>(409));
        Summary(s =>
        {
            s.Summary = "Replaces all fields, authors and ISBNs of a book.";
            s[400] = "A field is invalid; `code` names it.";
            s[403] = "`notAllowed`.";
            s[409] = "`isbnInUse`.";
        });
    }

    public override async Task HandleAsync(UpdateBookRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.UpdateAsync(LibraryHttp.Caller(User), req.Id, req, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
