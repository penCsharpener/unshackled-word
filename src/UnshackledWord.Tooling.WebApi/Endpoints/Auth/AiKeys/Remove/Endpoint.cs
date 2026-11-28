using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Auth.AiKeys.Remove;

/// <summary>Deletes the caller's own AI key of one agent profile (roadmap 0032.3).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<DeleteAiKeyRequest>
{
    private readonly AiKeyService _service;

    public Endpoint(AiKeyService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Delete("ai-keys/{profile}");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Description(b => b.Produces(204).Produces(404));
        Summary(s =>
        {
            s.Summary = "Deletes the caller's own key of a profile.";
            s[404] = "The caller has no key for this profile.";
        });
    }

    public override async Task HandleAsync(DeleteAiKeyRequest req, CancellationToken ct)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        if (await _service.RemoveAsync(userId, req.Profile, ct))
        {
            await Send.NoContentAsync(ct);
            return;
        }

        await Send.NotFoundAsync(ct);
    }
}

public sealed class Validator : Validator<DeleteAiKeyRequest>
{
    public Validator()
    {
        RuleFor(r => r.Profile).NotEmpty().MaximumLength(50);
    }
}
