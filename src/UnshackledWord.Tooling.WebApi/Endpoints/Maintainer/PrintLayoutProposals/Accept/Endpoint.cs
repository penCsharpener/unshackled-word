using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.PrintLayoutProposals.Accept;

/// <summary>Maintainer accepts a page suggestion (roadmap 0040.12): applied with audit <c>Source</c> <c>proposal</c>, logged in the admin log.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<AcceptPrintProposalRequest, object>
{
    private readonly PrintProposalService _service;

    public Endpoint(PrintProposalService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("print-layout-proposals/{id}/accept");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        // Without the default request type metadata, so a POST without body and content type is accepted.
        Description(b => b.Produces<AcceptPrintProposalResponse>(200).Produces<PrintLayoutProblem>(400).Produces<PrintLayoutProblem>(404)
            .Produces<PrintLayoutProblem>(409), clearDefaults: true);
        Summary(s =>
        {
            s.Summary = "Maintainer: validates the suggestion against the current neighbours and applies it. Body optional: `{ \"force\": true }` "
                        + "applies a stale one anyway.";
            s[400] = "The suggestion does not pass the page rules (now); `code` as for saving a page.";
            s[404] = "`notFound`.";
            s[409] = "`stale` (with `current`), `notPending`, `layoutNotAccepted`, `layoutRejected`; nothing changes.";
        });
    }

    public override async Task HandleAsync(AcceptPrintProposalRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var actorId = PrintLayoutHttp.Caller(User).UserId!.Value;
        var outcome = await _service.AcceptAsync(actorId, req.Id, req.Force, ct);
        await Send.ResponseAsync((object?)outcome.Accepted ?? outcome.Problem!, PrintLayoutHttp.StatusCode(outcome.Status), ct);
    }
}
