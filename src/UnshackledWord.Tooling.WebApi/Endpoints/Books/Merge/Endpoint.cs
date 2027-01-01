using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Merge;

/// <summary>Merges a duplicate book into another one: maintainers only (roadmap 0047.9).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<MergeLibraryEntryRequest, object>
{
    private readonly BookService _service;

    public Endpoint(BookService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("books/{id:int}/merge");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Description(b => b.Produces<BookResponse>(200).Produces<LibraryProblem>(400).Produces<LibraryProblem>(404).Produces<LibraryProblem>(409));
        Summary(s =>
        {
            s.Summary = "Deletes the book; readings and ISBNs move to it. Answers the remaining book.";
            s[400] = "`sameEntry`: `intoId` is the entry itself.";
            s[409] = "`pagesDiffer`: other page numbers; `bothReading`: a user has an open reading of both.";
        });
    }

    public override async Task HandleAsync(MergeLibraryEntryRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.MergeAsync(LibraryHttp.Caller(User), req.Id, req.IntoId, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
