using FastEndpoints;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Get;

/// <summary>One printed edition (roadmap 0040.8), visible as in the list.</summary>
public sealed class Endpoint : Endpoint<PrintLayoutIdRequest, object>
{
    private readonly PrintLayoutService _service;

    public Endpoint(PrintLayoutService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("printLayouts/{id}");
        Description(b => b.Produces<PrintLayoutResponse>(200).Produces<PrintLayoutProblem>(404));
        Summary(s => s.Summary = "One printed edition. 404 (`notFound`) if it does not exist or the caller may not see it.");
    }

    public override async Task HandleAsync(PrintLayoutIdRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var outcome = await _service.GetAsync(req.Id, PrintLayoutHttp.Caller(User), ct);
        await Send.ResponseAsync((object?)outcome.Response ?? outcome.Problem!, PrintLayoutHttp.StatusCode(outcome.Status), ct);
    }
}
