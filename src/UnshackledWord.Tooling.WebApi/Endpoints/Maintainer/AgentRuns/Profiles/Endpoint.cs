using System.Security.Claims;
using FastEndpoints;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.RuntimeSettings;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.AgentRuns.Profiles;

[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<List<AgentProfileDto>>
{
    private readonly IAgentRunService _service;
    private readonly IAiKeyResolver _keys;
    private readonly IAgentRunCaps _caps;

    public Endpoint(IAgentRunService service, IAiKeyResolver keys, IAgentRunCaps caps)
    {
        _service = service;
        _keys = keys;
        _caps = caps;
    }

    public override void Configure()
    {
        Get("agent-runs/profiles");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "The configured provider profiles (AgentMapping:Profiles) with default model, caps (the Admin token cap setting replaces maxTokensPerRun of profile and models when set) and, per caller, whether they are usable: keyRequired, keyStatus (own key, operator key for an Admin without own key, missing, ...) and unusableReason, plus the caller's further account models (accountModels, ollama with AllowAccountModels and own key only). Never returns a key.");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var statuses = await _keys.StatusesAsync(userId, _service.Profiles, ct);
        var accounts = await _keys.AccountModelsAsync(userId, ct);
        var tokenCap = await _caps.OverrideAsync(ct);
        var profiles = _service.Profiles.Select(p =>
        {
            var account = AccountList(p, statuses[p.Name], accounts);
            return new AgentProfileDto
            {
                Name = p.Name,
                Kind = p.Kind,
                Model = p.Model,
                Usable = statuses[p.Name].CanRun(),
                UnusableReason = statuses[p.Name].Reason(p.Name),
                KeyRequired = p.RequiresApiKey,
                KeyStatus = statuses[p.Name].Code(),
                MaxTokensPerRun = tokenCap ?? p.MaxTokensPerRun,
                MaxCostPerRun = p.MaxCostPerRun,
                MaxVersesPerPackage = p.MaxVersesPerPackage,
                MaxParallel = p.MaxParallel,
                Models = ModelList(p, tokenCap),
                AccountModels = account is null ? [] : AiAccountModels.Extra(p, account.Tags).ToList(),
                AccountModelsCheckedAt = account?.CheckedAt,
            };
        }).ToList();

        await Send.OkAsync(profiles, ct);
    }

    /// <summary>Roadmap 0032.7: the caller's account list counts only for a profile with <c>AllowAccountModels</c> run on the own key.</summary>
    private static AiAccountModelList? AccountList(AgentProfile p, AiKeyStatus status, IReadOnlyDictionary<string, AiAccountModelList> accounts) =>
        p.AllowAccountModels && status == AiKeyStatus.Ok ? accounts.GetValueOrDefault(AiKeyService.ProfileKey(p.Name)) : null;

    /// <summary>The default model first (added with zero prices when it is not configured), then the other curated models.</summary>
    private static List<AgentModelDto> ModelList(AgentProfile p, long? tokenCap)
    {
        var models = new List<AgentModelDto> { ToDto(p.ModelSettings(p.Model), p.Model, tokenCap) };
        models.AddRange(p.Models.Where(m => !AgentProfiles.SameTag(m.Tag, p.Model)).Select(m => ToDto(m, m.Tag, tokenCap)));

        return models;
    }

    private static AgentModelDto ToDto(AgentModelSettings m, string tag, long? tokenCap) => new()
    {
        Tag = tag,
        InputPricePerMillion = m.InputPricePerMillion,
        CachedInputPricePerMillion = m.CachedInputPricePerMillion,
        OutputPricePerMillion = m.OutputPricePerMillion,
        MaxTokensPerRun = tokenCap ?? m.MaxTokensPerRun,
        MaxCostPerRun = m.MaxCostPerRun,
        MaxVersesPerPackage = m.MaxVersesPerPackage,
    };
}
