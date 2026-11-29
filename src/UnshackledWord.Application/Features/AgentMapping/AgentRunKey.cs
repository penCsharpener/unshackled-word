using UnshackledWord.Application.Features.AiKeys;

namespace UnshackledWord.Application.Features.AgentMapping;

/// <summary>
/// The key of one running job and its model client (roadmap 0032.6, <c>04-run-key-resolution.md</c>), shared by the three executors:
/// <see cref="CheckAsync"/> before each package (removed or no longer Admin → the run stops, replaced → re-resolve and a new client),
/// <see cref="SucceededAsync"/> after each successful package (<c>LastUsedAt</c> at most once a minute) and <see cref="RejectedAsync"/>
/// on a provider 401/403. Lives only in the executor's scope.
/// </summary>
public sealed class AgentRunKey
{
    /// <summary>The shortest gap between two <c>LastUsedAt</c> writes of one run.</summary>
    public static readonly TimeSpan UsedInterval = TimeSpan.FromMinutes(1);

    private readonly IAiKeyResolver _keys;
    private readonly IAgentModelClientFactory _clients;
    private readonly AgentProfile _profile;
    private readonly AgentRunRecord _run;
    private readonly TimeProvider _time;
    private DateTimeOffset? _lastMarked;

    private AgentRunKey(IAiKeyResolver keys, IAgentModelClientFactory clients, AgentProfile profile, AgentRunRecord run, AiCredential credential, TimeProvider time)
    {
        _keys = keys;
        _clients = clients;
        _profile = profile;
        _run = run;
        _time = time;
        Credential = credential;
        Client = clients.Create(profile, credential);
    }

    public AiCredential Credential { get; private set; }

    /// <summary>The adapter for the current credential; a new one after the key was replaced.</summary>
    public IAgentModelClient Client { get; private set; }

    /// <summary>Resolves <c>run.KeyUserId</c> / <c>KeySource</c> (decrypts) and builds the client; the run note when there is no usable key.</summary>
    public static async Task<(AgentRunKey? Key, string? Error)> ResolveAsync(
        IAiKeyResolver keys, IAgentModelClientFactory clients, AgentProfile profile, AgentRunRecord run, TimeProvider? time = null, CancellationToken token = default)
    {
        var resolved = await keys.ResolveAsync(run.KeyUserId, run.KeySource, profile, token);
        return resolved.Credential is { } credential
            ? (new AgentRunKey(keys, clients, profile, run, credential, time ?? TimeProvider.System), null)
            : (null, resolved.Error);
    }

    /// <summary>Before each package: null to go on (with a new client after a replaced key), otherwise the note of the <c>failed</c> (resumable) run.</summary>
    public async Task<string?> CheckAsync(CancellationToken token = default)
    {
        if (Credential.IsNone)
        {
            return null;
        }

        var validity = await _keys.StillValidAsync(Credential, _profile, token);
        switch (validity.Kind)
        {
            case AiKeyValidityKind.Invalid:
                return validity.Error;
            case AiKeyValidityKind.Replaced:
                var again = await _keys.ResolveAsync(_run.KeyUserId, _run.KeySource, _profile, token);
                if (again.Credential is not { } credential)
                {
                    return again.Error;
                }

                Credential = credential;
                Client = _clients.Create(_profile, credential);
                _lastMarked = null;
                return null;
            default:
                return null;
        }
    }

    /// <summary>After a successful package: <c>LastUsedAt</c> and the cleared failure state, at most once per <see cref="UsedInterval"/>.</summary>
    public async Task SucceededAsync(CancellationToken token = default)
    {
        if (Credential.IsNone)
        {
            return;
        }

        var now = _time.GetUtcNow();
        if (_lastMarked is { } last && now - last < UsedInterval)
        {
            return;
        }

        _lastMarked = now;
        await _keys.MarkUsedAsync(Credential, token);
    }

    /// <summary>The provider rejected the key: marks an own row <c>rejected</c> and returns the run note (no retry).</summary>
    public Task<string> RejectedAsync(AgentModelException error, CancellationToken token = default) =>
        _keys.RejectedAsync(Credential, _profile, error.StatusCode, token);
}
