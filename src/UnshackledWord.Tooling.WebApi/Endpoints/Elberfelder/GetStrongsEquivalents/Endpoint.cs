using FastEndpoints;
using UnshackledWord.Application.Features.Lxx;
using UnshackledWord.Domain.WebApi.Elberfelder.GetStrongsEquivalents;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Elberfelder.GetStrongsEquivalents;

/// <summary>Septuagint equivalents per Strong's number (roadmap 0043.6). Only for the roles that may see them until the hand check of the sample is done.</summary>
[RequiresLogin]
public class Endpoint : Endpoint<GetStrongsEquivalentsRequest, GetStrongsEquivalentsResponse>
{
    private readonly LxxStrongsEquivalentService _service;

    public Endpoint(LxxStrongsEquivalentService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("strongsEquivalents/{Strongs}");
        Group<RouteGroupConfig>();
        Roles(ClaimsPrincipalExtensions.LxxEquivalentRoles);
        Description(b => b.Produces<GetStrongsEquivalentsResponse>(200).ProducesProblem(400));
    }

    public override async Task HandleAsync(GetStrongsEquivalentsRequest req, CancellationToken ct)
    {
        var response = await _service.GetAsync(req.Strongs, ct);
        if (response is null)
        {
            await Send.ErrorsAsync(400, ct);
            return;
        }

        // Must not outlive the session in the browser's HTTP cache.
        HttpContext.Response.Headers.CacheControl = "no-store";
        await Send.OkAsync(response, ct);
    }
}

public class GetStrongsEquivalentsValidator : Validator<GetStrongsEquivalentsRequest>
{
    public GetStrongsEquivalentsValidator()
    {
        Include(new GetStrongsEquivalentsRequestValidator());
    }
}
