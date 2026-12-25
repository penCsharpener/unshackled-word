using FastEndpoints;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.List;

/// <summary>Printed editions (roadmap 0040.8); public read of the active ones.</summary>
public sealed class Endpoint : EndpointWithoutRequest<ListPrintLayoutsResponse>
{
    private readonly PrintLayoutService _service;

    public Endpoint(PrintLayoutService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("printLayouts");
        Summary(s => s.Summary = "Printed editions by name with their ISBNs and the number of recorded pages. Public: active editions; a signed-in user also "
                                 + "gets their own proposed and rejected ones (`own`, `reason`), maintainers get all.");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        await Send.OkAsync(await _service.ListAsync(PrintLayoutHttp.Caller(User), ct), ct);
    }
}
