using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.PrintLayoutProposals.List;

/// <summary>The review queue of printed editions (roadmap 0040.12): proposed editions and pending page suggestions.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ListPrintProposalsRequest, PrintProposalReviewListResponse>
{
    private readonly PrintProposalService _service;

    public Endpoint(PrintProposalService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("print-layout-proposals");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Maintainer: `editions` (all proposed ones) and `pages` (pending page suggestions, query `page` and `pageSize` "
                                 + "1 to 200, `total`), each page with `current`, `proposed` (or `problem`), author, `baseUpdatedAt` and `stale`.");
    }

    public override async Task HandleAsync(ListPrintProposalsRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        await Send.OkAsync(await _service.ListPendingAsync(PrintLayoutHttp.Caller(User), req.Page, req.PageSize, ct), ct);
    }
}
