using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Auth;
using UnshackledWord.Infrastructure.AiKeys;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Auth.AiKeys.Test;

/// <summary>
/// Tests the caller's stored key of one profile (roadmap 0032.7): one model-list call to the provider, no tokens spent, strict per-user limit.
/// Stores the account's models for the run dialogs. The key is never logged or returned.
/// </summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<TestAiKeyRequest, TestAiKeyResponse>
{
    private readonly AiKeyProbe _probe;

    public Endpoint(AiKeyProbe probe)
    {
        _probe = probe;
    }

    public override void Configure()
    {
        Post("ai-keys/{profile}/test");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Description(b => b.Produces<TestAiKeyResponse>(200).ProducesProblem(400).Produces(404).Produces(409).Produces(429));
        Summary(s =>
        {
            s.Summary = "Calls the provider's model list once with the caller's stored key: status ok | rejected | unreachable, the account's models and the configured tags it lacks.";
            s[400] = "Unknown profile, profile needs no key, or the stored key cannot be used (unreadable, profile now on another host).";
            s[404] = "The caller has no key for this profile.";
            s[409] = "Key storage is disabled (no AiKeys:MasterKeys configured).";
            s[429] = "Too many key tests; try again later.";
        });
    }

    public override async Task HandleAsync(TestAiKeyRequest req, CancellationToken ct)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var result = await _probe.TestAsync(userId, req.Profile, ct);

        switch (result.Outcome)
        {
            case AiKeyProbeOutcome.Tested:
                await Send.OkAsync(result.Response!, ct);
                return;
            case AiKeyProbeOutcome.NoKey:
                await Send.NotFoundAsync(ct);
                return;
            case AiKeyProbeOutcome.StorageDisabled:
                await Send.StringAsync("AI key storage is disabled.", StatusCodes.Status409Conflict, cancellation: ct);
                return;
            case AiKeyProbeOutcome.TooManyRequests:
                await Send.StringAsync(result.Error!, StatusCodes.Status429TooManyRequests, cancellation: ct);
                return;
            default:
                AddError(r => r.Profile, result.Outcome switch
                {
                    AiKeyProbeOutcome.UnknownProfile => "Unknown profile.",
                    AiKeyProbeOutcome.KeyNotRequired => "This profile needs no key.",
                    _ => result.Error ?? "The stored key cannot be used.",
                });
                await Send.ErrorsAsync(cancellation: ct);
                return;
        }
    }
}

public sealed class Validator : Validator<TestAiKeyRequest>
{
    public Validator()
    {
        RuleFor(r => r.Profile).NotEmpty().MaximumLength(50);
    }
}
