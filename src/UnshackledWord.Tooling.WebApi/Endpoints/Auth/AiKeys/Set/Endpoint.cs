using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Auth;
using UnshackledWord.Infrastructure.AiKeys;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Auth.AiKeys.Set;

/// <summary>
/// Stores or replaces the caller's own AI key for one agent profile (roadmap 0032.3), then tests it once (roadmap 0032.7: account models,
/// a rejected key is marked; skipped when the per-user test limit is used up). The key is never logged or returned.
/// </summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<SetAiKeyRequest, AiKeyItem>
{
    private readonly AiKeyService _service;
    private readonly AiKeyProbe _probe;

    public Endpoint(AiKeyService service, AiKeyProbe probe)
    {
        _service = service;
        _probe = probe;
    }

    public override void Configure()
    {
        Put("ai-keys/{profile}");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Description(b => b.Produces<AiKeyItem>(200).ProducesProblem(400).ProducesProblem(409));
        Summary(s =>
        {
            s.Summary = "Stores (or replaces) the caller's own key for a configured agent profile; encrypted at rest, the response never contains it.";
            s[400] = "Unknown profile, profile needs no key, key shorter than 16 or longer than 512 characters, or whitespace inside.";
            s[409] = "Key storage is disabled (no AiKeys:MasterKeys configured).";
        });
    }

    public override async Task HandleAsync(SetAiKeyRequest req, CancellationToken ct)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var result = await _service.SetAsync(userId, req.Profile, AiSecret.From(req.ApiKey), ct);

        switch (result.Status)
        {
            case AiKeySetStatus.Ok:
                await Send.OkAsync(await TestAsync(userId, result.Item!, ct), ct);
                return;
            case AiKeySetStatus.StorageDisabled:
                await Send.StringAsync("AI key storage is disabled.", StatusCodes.Status409Conflict, cancellation: ct);
                return;
            default:
                AddError(r => r.Profile, result.Status == AiKeySetStatus.UnknownProfile ? "Unknown profile." : "This profile needs no key.");
                await Send.ErrorsAsync(cancellation: ct);
                return;
        }
    }

    /// <summary>The test after the save: the item reflects a rejection and the new model list date.</summary>
    private async Task<AiKeyItem> TestAsync(int userId, AiKeyItem item, CancellationToken ct)
    {
        if ((await _probe.TestAsync(userId, item.Profile, ct)).Response is not { } test)
        {
            return item;
        }

        item.ModelsCheckedAt = test.ModelsCheckedAt ?? item.ModelsCheckedAt;
        if (test.Status == AiKeyTestStatuses.Rejected)
        {
            item.LastFailure = AiKeyFailures.Rejected;
            item.LastFailedAt = DateTime.UtcNow;
        }

        return item;
    }
}

public sealed class Validator : Validator<SetAiKeyRequest>
{
    public Validator()
    {
        RuleFor(r => r.Profile).NotEmpty().MaximumLength(50);
        RuleFor(r => r.ApiKey)
            .NotEmpty()
            .Length(AiKeyLimits.MinLength, AiKeyLimits.MaxLength).WithMessage($"The key must be {AiKeyLimits.MinLength} to {AiKeyLimits.MaxLength} characters long.")
            .Must(AiKeyLimits.HasNoWhitespace).WithMessage("The key must not contain whitespace.")
            .Must(AiKeyLimits.IsPrintableAscii).WithMessage("The key may only contain printable ASCII characters.");
    }
}
