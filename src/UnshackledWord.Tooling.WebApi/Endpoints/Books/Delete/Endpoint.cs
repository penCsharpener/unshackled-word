using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Delete;

/// <summary>Deletes a book nobody reads: its creator and maintainers (roadmap 0047.2).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<BookIdRequest, object>
{
    private readonly BookService _service;

    public Endpoint(BookService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Delete("books/{id:int}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces(204).Produces<LibraryProblem>(403).Produces<LibraryProblem>(404).Produces<LibraryProblem>(409));
        Summary(s =>
        {
            s.Summary = "Deletes a book.";
            s[403] = "`notAllowed`.";
            s[409] = "`inUse`: somebody has a reading of the book.";
        });
    }

    public override async Task HandleAsync(BookIdRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.DeleteAsync(LibraryHttp.Caller(User), req.Id, ct);
        if (outcome.Status == LibraryStatus.Ok)
        {
            await Send.NoContentAsync(ct);
            return;
        }

        await Send.ResponseAsync(outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
