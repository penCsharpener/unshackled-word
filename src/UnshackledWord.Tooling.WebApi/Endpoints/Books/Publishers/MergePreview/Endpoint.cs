using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Books.Publishers.MergePreview;

/// <summary>What merging a publisher would move, for the confirmation (roadmap 0047.9): maintainers only.</summary>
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
        Get("publishers/{id:int}/merge-preview");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Description(b => b.Produces<MergePreviewResponse>(200).Produces<LibraryProblem>(400).Produces<LibraryProblem>(404));
        Summary(s =>
        {
            s.Summary = "Numbers only; `code` says why the merge would be refused.";
            s[400] = "`sameEntry`: `intoId` is the entry itself.";
        });
    }

    public override async Task HandleAsync(MergeLibraryEntryRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.PreviewMergeAsync(LibraryHttp.Caller(User), req.Id, req.IntoId, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, LibraryHttp.StatusCode(outcome.Status), ct);
    }
}
