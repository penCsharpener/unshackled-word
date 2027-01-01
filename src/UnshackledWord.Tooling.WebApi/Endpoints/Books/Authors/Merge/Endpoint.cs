using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Authors.Merge;

/// <summary>Merges a duplicate author into another one: maintainers only (roadmap 0047.9).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<MergeLibraryEntryRequest, object>
{
    private readonly AuthorService _service;

    public Endpoint(AuthorService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("authors/{id:int}/merge");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Description(b => b.Produces<AuthorResponse>(200).Produces<LibraryProblem>(400).Produces<LibraryProblem>(404));
        Summary(s =>
        {
            s.Summary = "Deletes the author; its books name the other author. Answers the remaining author.";
            s[400] = "`sameEntry`: `intoId` is the entry itself.";
        });
    }

    public override async Task HandleAsync(MergeLibraryEntryRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.MergeAsync(LibraryHttp.Caller(User), req.Id, req.IntoId, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
