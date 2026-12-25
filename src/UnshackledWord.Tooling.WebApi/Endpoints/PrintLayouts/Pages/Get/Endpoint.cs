using FastEndpoints;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Pages.Get;

/// <summary>One page of a printed edition for the editor (roadmap 0040.10), visible as the edition.</summary>
public sealed class Endpoint : Endpoint<PrintPageIdRequest, object>
{
    private readonly PrintPageService _service;

    public Endpoint(PrintPageService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("printLayouts/{id}/pages/{page}");
        Description(b => b.Produces<PrintPageResponse>(200).Produces<PrintLayoutProblem>(400).Produces<PrintLayoutProblem>(404));
        Summary(s =>
        {
            s.Summary = "Column starts (recorded or estimated), paragraphs, line count and start of the next page.";
            s[400] = "`pageOutOfRange`.";
            s[404] = "`notFound`.";
        });
    }

    public override async Task HandleAsync(PrintPageIdRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.GetAsync(req.Id, req.Page, PrintLayoutHttp.Caller(User), ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, PrintLayoutHttp.StatusCode(outcome.Status), ct);
    }
}
