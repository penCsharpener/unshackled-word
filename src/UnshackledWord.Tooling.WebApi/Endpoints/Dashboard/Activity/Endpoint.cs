using System.Security.Claims;
using FastEndpoints;
using UnshackledWord.Application.Features.Dashboard;
using UnshackledWord.Domain.WebApi.Dashboard;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Dashboard.Activity;

/// <summary>The signed-in user's activity for the dashboard (roadmap 0046.5).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<GetActivityRequest, ActivityResponse>
{
    private readonly ActivityService _service;

    public Endpoint(ActivityService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("activity");
        Group<RouteGroupConfig>();
        Summary(s => s.Summary = "Own verses and card reviews of the last 28 local days, current and longest streak, and pace of the active read-through. `timeZone` is an IANA name.");
    }

    public override async Task HandleAsync(GetActivityRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await Send.OkAsync(await _service.GetAsync(userId, req.TimeZone!, ct), ct);
    }
}

public sealed class Validator : Validator<GetActivityRequest>
{
    public Validator()
    {
        Include(new GetActivityRequestValidator(async (name, token) =>
        {
            using var scope = CreateScope();

            return await scope.Resolve<IActivityRepository>().TimeZoneExistsAsync(name, token);
        }));
    }
}
