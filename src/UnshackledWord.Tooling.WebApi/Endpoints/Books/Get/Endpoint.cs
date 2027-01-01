using FastEndpoints;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Get;

/// <summary>One book of the library (roadmap 0047.2).</summary>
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
        Get("books/{id:int}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<BookResponse>(200).Produces<LibraryProblem>(404));
        Summary(s => s.Summary = "One book with `canEdit`.");
    }

    public override async Task HandleAsync(BookIdRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.GetAsync(LibraryHttp.Caller(User), req.Id, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
