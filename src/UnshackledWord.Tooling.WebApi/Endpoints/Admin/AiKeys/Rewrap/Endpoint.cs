using System.Security.Claims;
using FastEndpoints;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.UserAdmin;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Admin.AiKeys.Rewrap;

/// <summary>
/// "Neu verschlüsseln" (roadmap 0032.9): re-encrypts every stored key not on the active master key id, in batches of 100;
/// unreadable rows stay untouched. Admin log <c>ai_keys_rewrapped</c> with counts only.
/// </summary>
[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<AiKeyRewrapResponse>
{
    private readonly AiKeyRotation _rotation;

    public Endpoint(AiKeyRotation rotation)
    {
        _rotation = rotation;
    }

    public override void Configure()
    {
        Post("ai-keys/rewrap");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin);
        Description(b => b.Produces<AiKeyRewrapResponse>(200).ProducesProblem(409));
        Summary(s =>
        {
            s.Summary = "Admin: re-encrypts all stored AI keys with the active master key (fresh nonce, same binding); returns counts only.";
            s[409] = "Key storage is disabled (no AiKeys:MasterKeys configured).";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var actorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (await _rotation.RewrapAsync(actorId, ct) is not { } result)
        {
            await Send.StringAsync("AI key storage is disabled.", StatusCodes.Status409Conflict, cancellation: ct);
            return;
        }

        await Send.OkAsync(result, ct);
    }
}
