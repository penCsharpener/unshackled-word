using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Publishers.Merge;

/// <summary>Merges a duplicate publisher into another one: maintainers only (roadmap 0047.9).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<MergeLibraryEntryRequest, object>
{
    private readonly PublisherService _service;

    public Endpoint(PublisherService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("publishers/{id:int}/merge");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Description(b => b.Produces<PublisherResponse>(200).Produces<LibraryProblem>(400).Produces<LibraryProblem>(404));
        Summary(s =>
        {
            s.Summary = "Deletes the publisher; its books name the other publisher. Answers the remaining publisher.";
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
