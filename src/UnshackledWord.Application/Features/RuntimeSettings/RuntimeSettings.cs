using System.Globalization;
using UnshackledWord.Application.Features.AgentMapping;

namespace UnshackledWord.Application.Features.RuntimeSettings;

/// <summary>Keys of table <c>AppSettings</c> (migration 0066).</summary>
public static class AppSettingKeys
{
    /// <summary>Token cap of new agent runs; replaces the profile's <c>MaxTokensPerRun</c> when set.</summary>
    public const string AgentMaxTokensPerRun = "AgentMaxTokensPerRun";
}

/// <summary>A stored setting.</summary>
public sealed class AppSettingRecord
{
    public string Key { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; init; }
    public int UpdatedByUserId { get; init; }
}

/// <summary>Table <c>AppSettings</c>: runtime settings an Admin changes; a missing row means the configuration applies.</summary>
public interface IAppSettingsRepository
{
    Task<AppSettingRecord?> GetAsync(string key, CancellationToken token = default);

    /// <summary>Stores <paramref name="value"/>, or removes the row when it is null, and appends <c>app_setting_changed</c> to the admin log in the same transaction.</summary>
    Task SetAsync(string key, string? value, int actorUserId, CancellationToken token = default);
}

/// <summary>Rules of the setting <see cref="AppSettingKeys.AgentMaxTokensPerRun"/>.</summary>
public static class AgentTokenCap
{
    /// <summary>Upper bound of the setting (one trillion tokens).</summary>
    public const long Max = 1_000_000_000_000;

    public static bool IsValid(long value) => value is > 0 and <= Max;

    /// <summary>The stored value as a cap; null for no row or a value that is not a valid cap (then the profile applies).</summary>
    public static long? Parse(string? value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && IsValid(parsed) ? parsed : null;

    public static string Format(long value) => value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// The token cap a new agent run gets (stored on <c>AgentRuns.MaxTokens</c> at creation): the request's own cap wins, then the Admin setting
/// <see cref="AppSettingKeys.AgentMaxTokensPerRun"/>, then the profile (<see cref="AgentProfile.EffectiveMaxTokens"/>). Every run service resolves the cap here.
/// A resumed run keeps its stored cap.
/// </summary>
public interface IAgentRunCaps
{
    /// <summary>The Admin override, or null when the profile caps apply.</summary>
    Task<long?> OverrideAsync(CancellationToken token = default);

    Task<long?> MaxTokensAsync(AgentProfile profile, string model, long? requested, CancellationToken token = default);
}

public sealed class AgentRunCaps : IAgentRunCaps
{
    private readonly IAppSettingsRepository _settings;

    public AgentRunCaps(IAppSettingsRepository settings)
    {
        _settings = settings;
    }

    public async Task<long?> OverrideAsync(CancellationToken token = default) =>
        AgentTokenCap.Parse((await _settings.GetAsync(AppSettingKeys.AgentMaxTokensPerRun, token))?.Value);

    public async Task<long?> MaxTokensAsync(AgentProfile profile, string model, long? requested, CancellationToken token = default) =>
        requested ?? await OverrideAsync(token) ?? profile.EffectiveMaxTokens(model);
}

/// <summary>Caps from the profiles only (no setting); for tools and tests without a database.</summary>
public sealed class ProfileOnlyAgentRunCaps : IAgentRunCaps
{
    public static readonly ProfileOnlyAgentRunCaps Instance = new();

    public Task<long?> OverrideAsync(CancellationToken token = default) => Task.FromResult<long?>(null);

    public Task<long?> MaxTokensAsync(AgentProfile profile, string model, long? requested, CancellationToken token = default) =>
        Task.FromResult(requested ?? profile.EffectiveMaxTokens(model));
}
