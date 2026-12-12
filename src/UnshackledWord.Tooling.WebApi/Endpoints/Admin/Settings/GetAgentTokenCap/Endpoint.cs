using FastEndpoints;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.RuntimeSettings;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Admin;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Admin.Settings.GetAgentTokenCap;

/// <summary>Admin: the token cap of new agent runs (setting <c>AgentMaxTokensPerRun</c>) and the configured profile caps it replaces.</summary>
[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<AgentTokenCapResponse>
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
        Get("settings/agent-token-cap");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin);
        Summary(s => s.Summary = "Admin: token cap of new agent runs (value omitted = the profile caps apply) and the configured caps per profile and model.");
    }

    public override async Task HandleAsync(CancellationToken ct) =>
        await Send.OkAsync(AgentTokenCapHttp.Build(await _settings.GetAsync(AppSettingKeys.AgentMaxTokensPerRun, ct), _runs.Profiles), ct);
}
