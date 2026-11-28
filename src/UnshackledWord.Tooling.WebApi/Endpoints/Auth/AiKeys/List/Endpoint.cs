using System.Security.Claims;
using FastEndpoints;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Auth.AiKeys.List;

[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<ListAiKeysResponse>
{
    private readonly AiKeyService _service;

    public Endpoint(AiKeyService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("ai-keys");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Lists the configured agent profiles with the caller's own stored AI key per profile (metadata only, never the key).");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await Send.OkAsync(await _service.ListAsync(userId, ct), ct);
    }
}
