using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.RuntimeSettings;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Admin;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Admin.Settings.SetAgentTokenCap;

/// <summary>
/// Admin: sets or removes the token cap of new agent runs (setting <c>AgentMaxTokensPerRun</c>); admin log <c>app_setting_changed</c> with old and new value.
/// Runs created afterwards get it as <c>AgentRuns.MaxTokens</c> unless their request names a cap; existing runs keep theirs.
/// </summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<SetAgentTokenCapRequest, AgentTokenCapResponse>
{
    private readonly IAppSettingsRepository _settings;
    private readonly IAgentRunService _runs;

    public Endpoint(IAppSettingsRepository settings, IAgentRunService runs)
    {
        _settings = settings;
        _runs = runs;
    }

    public override void Configure()
    {
        Put("settings/agent-token-cap");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin);
        Description(b => b.Produces<AgentTokenCapResponse>(200).ProducesProblem(400));
        Summary(s => s.Summary = "Admin: sets the token cap of new agent runs (1 .. 1,000,000,000,000), or removes it with value null so the profile caps apply again.");
    }

    public override async Task HandleAsync(SetAgentTokenCapRequest req, CancellationToken ct)
    {
        var actorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await _settings.SetAsync(AppSettingKeys.AgentMaxTokensPerRun, req.Value is { } value ? AgentTokenCap.Format(value) : null, actorId, ct);

        await Send.OkAsync(AgentTokenCapHttp.Build(await _settings.GetAsync(AppSettingKeys.AgentMaxTokensPerRun, ct), _runs.Profiles), ct);
    }
}

public sealed class SetAgentTokenCapValidator : Validator<SetAgentTokenCapRequest>
{
    public SetAgentTokenCapValidator()
    {
        RuleFor(x => x.Value)
            .Must(v => v is null || AgentTokenCap.IsValid(v.Value))
            .WithMessage($"value must be 1 to {AgentTokenCap.Max} (or null to use the profile caps).");
    }
}
