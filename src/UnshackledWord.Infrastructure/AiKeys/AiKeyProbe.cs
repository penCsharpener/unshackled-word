using Microsoft.Extensions.Logging;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Domain.WebApi.Auth;

namespace UnshackledWord.Infrastructure.AiKeys;

public enum AiKeyProbeOutcome
{
    /// <summary>The provider answered; <see cref="AiKeyProbeResult.Response"/> says <c>ok</c>, <c>rejected</c> or <c>unreachable</c>.</summary>
    Tested,

    UnknownProfile,
    KeyNotRequired,
    StorageDisabled,

    /// <summary>The caller has no own key for the profile.</summary>
    NoKey,

    /// <summary>The stored key cannot be used (unreadable, other host); <see cref="AiKeyProbeResult.Error"/> says why.</summary>
    Unusable,

    /// <summary><see cref="AiKeyProbeLimiter"/> refused: too many tests.</summary>
    TooManyRequests,
}

public sealed record AiKeyProbeResult(AiKeyProbeOutcome Outcome, TestAiKeyResponse? Response = null, string? Error = null);

/// <summary>
/// The key test (roadmap 0032.7, <c>POST api/auth/ai-keys/{profile}/test</c>, also run after every key save): resolves the caller's own key
/// through <see cref="IAiKeyResolver"/> and lists the account's models through the run adapter (<see cref="IAgentModelLister"/>), so the
/// credential and redaction path is the one of a run. The URL is the configured profile <c>BaseUrl</c> (no user input, no SSRF).
/// <c>ok</c> stores the tags in <c>AccountModels</c> / <c>ModelsCheckedAt</c>; <c>rejected</c> marks the row like a run would.
/// Logs profile, user id and status only, never the key.
/// </summary>
public sealed class AiKeyProbe
{
    private readonly AiKeyService _keys;
    private readonly IAiKeyResolver _resolver;
    private readonly IAiKeyRepository _repository;
    private readonly IAgentModelLister _lister;
    private readonly AiKeyProbeLimiter _limiter;
    private readonly ILogger<AiKeyProbe> _logger;

    public AiKeyProbe(AiKeyService keys, IAiKeyResolver resolver, IAiKeyRepository repository, IAgentModelLister lister, AiKeyProbeLimiter limiter, ILogger<AiKeyProbe> logger)
    {
        _keys = keys;
        _resolver = resolver;
        _repository = repository;
        _lister = lister;
        _limiter = limiter;
        _logger = logger;
    }

    public async Task<AiKeyProbeResult> TestAsync(int userId, string profileName, CancellationToken token = default)
    {
        switch (_keys.Check(profileName, out var profile))
        {
            case AiKeySetStatus.UnknownProfile:
                return new AiKeyProbeResult(AiKeyProbeOutcome.UnknownProfile);
            case AiKeySetStatus.KeyNotRequired:
                return new AiKeyProbeResult(AiKeyProbeOutcome.KeyNotRequired);
            case AiKeySetStatus.StorageDisabled:
                return new AiKeyProbeResult(AiKeyProbeOutcome.StorageDisabled);
        }

        var resolution = await _resolver.ResolveForTestAsync(userId, profile!, token);
        if (resolution.Credential is not { } credential)
        {
            return new AiKeyProbeResult(resolution.NoKey ? AiKeyProbeOutcome.NoKey : AiKeyProbeOutcome.Unusable, Error: resolution.Error);
        }

        if (!_limiter.TryAcquire(userId))
        {
            return new AiKeyProbeResult(AiKeyProbeOutcome.TooManyRequests,
                Error: $"Höchstens {AiKeyProbeLimiter.PermitLimit} Tests in {AiKeyProbeLimiter.Window.TotalMinutes:0} Minuten. Bitte später erneut testen.");
        }

        var listing = await _lister.ListModelsAsync(profile!, credential, token);
        var response = await ReportAsync(profile!, credential, listing, token);
        _logger.LogInformation("AI key test of profile {Profile} by user {UserId}: {Status} ({Models} models)", profile!.Name, userId, response.Status, response.Models.Count);

        return new AiKeyProbeResult(AiKeyProbeOutcome.Tested, response);
    }

    private async Task<TestAiKeyResponse> ReportAsync(AgentProfile profile, AiCredential credential, AgentModelListing listing, CancellationToken token)
    {
        var configured = AiAccountModels.ConfiguredTags(profile);
        switch (listing.Status)
        {
            case AgentModelListStatus.Ok:
                var tags = AiAccountModels.Clean(listing.Tags);
                var checkedAt = credential is { KeyId: { } keyId, UpdatedAt: { } updatedAt }
                    ? await _repository.SetAccountModelsAsync(keyId, updatedAt, AiAccountModels.ToJson(tags), token)
                    : null;

                return new TestAiKeyResponse
                {
                    Ok = true,
                    Status = AiKeyTestStatuses.Ok,
                    Models = tags,
                    ConfiguredTags = configured,
                    MissingConfiguredTags = AiAccountModels.Missing(profile, tags),
                    AccountModels = AiAccountModels.Extra(profile, tags),
                    ModelsCheckedAt = checkedAt,
                };
            case AgentModelListStatus.Rejected:
                return new TestAiKeyResponse
                {
                    Status = AiKeyTestStatuses.Rejected,
                    ConfiguredTags = configured,
                    Message = await _resolver.RejectedAsync(credential, profile, listing.StatusCode, token),
                };
            default:
                return new TestAiKeyResponse
                {
                    Status = AiKeyTestStatuses.Unreachable,
                    ConfiguredTags = configured,
                    Message = $"Anbieter nicht erreichbar oder unerwartete Antwort: {SecretRedactor.Redact(listing.Error, credential.Secret)}",
                };
        }
    }
}

/// <summary><c>status</c> of <see cref="TestAiKeyResponse"/>.</summary>
public static class AiKeyTestStatuses
{
    public const string Ok = "ok";
    public const string Rejected = "rejected";
    public const string Unreachable = "unreachable";
}
