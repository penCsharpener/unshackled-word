using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.RuntimeSettings;
using UnshackledWord.Domain.WebApi.Admin;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Admin.Settings;

/// <summary>Builds the response of the token cap setting: the stored override and the configured caps it replaces.</summary>
public static class AgentTokenCapHttp
{
    public static AgentTokenCapResponse Build(AppSettingRecord? record, IEnumerable<AgentProfile> profiles)
    {
        var response = new AgentTokenCapResponse
        {
            Value = AgentTokenCap.Parse(record?.Value),
            Max = AgentTokenCap.Max,
        };
        response.UpdatedAt = response.Value is null ? null : record?.UpdatedAt;

        foreach (var profile in profiles)
        {
            response.ProfileDefaults.Add(new AgentTokenCapDefault { Profile = profile.Name, MaxTokensPerRun = profile.MaxTokensPerRun });
            response.ProfileDefaults.AddRange(profile.Models
                .Where(m => m.MaxTokensPerRun is not null)
                .Select(m => new AgentTokenCapDefault { Profile = profile.Name, Model = m.Tag, MaxTokensPerRun = m.MaxTokensPerRun }));
        }

        return response;
    }
}
