using FastEndpoints;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Pages.Clear;

/// <summary>Removes what is recorded for one page (roadmap 0040.10); maintainers only.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ClearPrintPageRequest, object>
{
    private readonly PrintPageService _service;

    public Endpoint(PrintPageService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Delete("printLayouts/{id}/pages/{page}");
        Description(b => b.Produces<PrintPageResponse>(200).Produces<PrintLayoutProblem>(400).Produces<PrintLayoutProblem>(403)
            .Produces<PrintLayoutProblem>(404).Produces<PrintLayoutProblem>(409));
        Summary(s =>
        {
            s.Summary = "Maintainer: removes column starts, paragraphs and line count of the page (query `updatedAt` as loaded) and answers its "
                        + "estimated state. The start of the next page stays.";
            s[403] = "`notAllowed`.";
            s[409] = "`stale`.";
        });
    }

    public override async Task HandleAsync(ClearPrintPageRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.ClearAsync(req.Id, req.Page, PrintLayoutHttp.Caller(User), req.UpdatedAt, ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, PrintLayoutHttp.StatusCode(outcome.Status), ct);
    }
}
