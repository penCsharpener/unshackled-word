using System.Text.Json;
using UnshackledWord.Application.Features.AgentMapping;

namespace UnshackledWord.Application.Features.AiKeys;

/// <summary>The model tags of one stored key's account (<c>UserAiKeys.AccountModels</c>) and when they were read.</summary>
public sealed record AiAccountModelList(IReadOnlyList<string> Tags, DateTime? CheckedAt);

/// <summary>
/// Account models (roadmap 0032.7, <c>06-ollama-models.md</c>): the tags a key's account offers, compared with the curated models of the
/// profile. Pure rules, shared by the key test, the profile list and the start/resume check.
/// </summary>
public static class AiAccountModels
{
    /// <summary>At most this many tags are stored per key (migration 0060).</summary>
    public const int MaxTags = 500;

    private const int MaxTagLength = 200;

    /// <summary>Trimmed, non-empty, distinct (ordinal), sorted, at most <see cref="MaxTags"/>; overlong tags are dropped.</summary>
    public static IReadOnlyList<string> Clean(IEnumerable<string?> tags) =>
        tags
            .Select(t => t?.Trim() ?? string.Empty)
            .Where(t => t.Length is > 0 and <= MaxTagLength)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .Take(MaxTags)
            .ToList();

    /// <summary>
    /// Whether an account tag is the configured one: the same tag (<see cref="AgentProfiles.SameTag"/>), or the account lists the bare
    /// configured tag with Ollama's implicit <c>:latest</c>.
    /// </summary>
    public static bool Matches(string configured, string account) =>
        AgentProfiles.SameTag(configured, account)
        || !configured.Contains(':') && AgentProfiles.SameTag(configured + ":latest", account);

    /// <summary>The curated tags of a profile: the default model first, then the other configured models.</summary>
    public static IReadOnlyList<string> ConfiguredTags(AgentProfile profile)
    {
        var tags = new List<string> { profile.Model };
        tags.AddRange(profile.Models.Select(m => m.Tag).Where(t => !AgentProfiles.SameTag(t, profile.Model)));

        return tags;
    }

    /// <summary>Configured tags the account does not offer (a typo in the config or a model the account lacks).</summary>
    public static IReadOnlyList<string> Missing(AgentProfile profile, IReadOnlyList<string> account) =>
        ConfiguredTags(profile).Where(c => !account.Any(a => Matches(c, a))).ToList();

    /// <summary>The account's further models a run may pick (empty unless the profile allows account models).</summary>
    public static IReadOnlyList<string> Extra(AgentProfile profile, IReadOnlyList<string> account) =>
        profile.AllowAccountModels
            ? account.Where(a => !ConfiguredTags(profile).Any(c => Matches(c, a))).ToList()
            : [];

    /// <summary>
    /// The start/resume rule: a curated model always; an uncurated one only on an own key (<paramref name="keySource"/> <c>own</c>) of a profile
    /// with <see cref="AgentProfile.AllowAccountModels"/> whose account list contains it.
    /// </summary>
    public static bool IsAvailable(AgentProfile profile, string model, string? keySource, IReadOnlyList<string>? account) =>
        profile.IsCurated(model)
        || profile.AllowAccountModels && keySource == AiKeySources.Own && account is not null && account.Contains(model.Trim(), StringComparer.Ordinal);

    /// <summary>The 400 text of a refused start or resume.</summary>
    public static string Unavailable(AgentProfile profile, string model, string? keySource) =>
        keySource == AiKeySources.Own && profile.AllowAccountModels
            ? $"Modell {model} nicht verfügbar für diesen Schlüssel: weder kuratiert noch in der Modellliste deines Kontos für Profil {profile.Name}. \"Testen\" unter Konto › KI-Schlüssel aktualisiert die Liste."
            : $"Modell {model} nicht verfügbar für diesen Schlüssel: nicht kuratiert für Profil {profile.Name}. Modelle aus dem eigenen Konto gibt es nur mit eigenem Schlüssel.";

    public static string ToJson(IReadOnlyList<string> tags) => JsonSerializer.Serialize(tags);

    /// <summary>The stored JSON array; null or anything unreadable gives null (never tested).</summary>
    public static IReadOnlyList<string>? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<List<string?>>(json) is { } list ? Clean(list) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
