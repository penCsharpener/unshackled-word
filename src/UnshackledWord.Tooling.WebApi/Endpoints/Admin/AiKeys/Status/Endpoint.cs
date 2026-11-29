using FastEndpoints;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.UserAdmin;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Admin.AiKeys.Status;

/// <summary>Master key rotation status (roadmap 0032.9): storage state, rows per master key id, users with keys. Never key characters.</summary>
[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<AiKeyStorageStatus>
{
    private readonly AiKeyRotation _rotation;

    public Endpoint(AiKeyRotation rotation)
    {
        _rotation = rotation;
    }

    public override void Configure()
    {
        Get("ai-keys/status");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin);
        Summary(s => s.Summary = "Admin: personal AI key storage state, stored rows per master key id and the users holding keys (names and profiles only).");
        Description(b => b.Produces<AiKeyStorageStatus>(200));
    }

    public override async Task HandleAsync(CancellationToken ct) =>
        await Send.OkAsync(await _rotation.StatusAsync(ct), ct);
}
