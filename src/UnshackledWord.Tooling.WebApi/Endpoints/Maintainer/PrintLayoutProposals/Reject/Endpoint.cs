using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.PrintLayoutProposals.Reject;

/// <summary>Maintainer rejects a page suggestion (roadmap 0040.12) with an optional reason the author sees; logged in the admin log.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<RejectPrintProposalRequest, object>
{
    private readonly PrintProposalService _service;

    public Endpoint(PrintProposalService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("print-layout-proposals/{id}/reject");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        // Without the default request type metadata, so a POST without body and content type is accepted.
        Description(b => b.Produces<PrintPageProposalResponse>(200).Produces<PrintLayoutProblem>(400).Produces<PrintLayoutProblem>(404)
            .Produces<PrintLayoutProblem>(409), clearDefaults: true);
        Summary(s =>
        {
            s.Summary = "Maintainer: rejects a pending suggestion; body optional `{ \"reason\": \"…\" }` (max 500 characters, trimmed, empty = none).";
            s[400] = "`reason`: too long.";
            s[404] = "`notFound`.";
            s[409] = "`notPending`.";
        });
    }

    public override async Task HandleAsync(RejectPrintProposalRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var actorId = PrintLayoutHttp.Caller(User).UserId!.Value;
        var outcome = await _service.RejectAsync(actorId, req.Id, req.Reason, ct);
        await Send.ResponseAsync((object?)outcome.Proposal ?? outcome.Problem!, PrintLayoutHttp.StatusCode(outcome.Status), ct);
    }
}
