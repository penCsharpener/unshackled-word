using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;

namespace UnshackledWord.Infrastructure.AgentModels;

/// <summary>Picks the adapter of a profile's <see cref="AgentProfile.Kind"/>; also lists an account's models through the same adapter (key test). One shared <see cref="HttpClient"/> (long timeout: a local model can take minutes per package).</summary>
public sealed class AgentModelClientFactory : IAgentModelClientFactory, IAgentModelLister
{
    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromMinutes(10) };

    private readonly HttpClient _http;
    private readonly AgentRetryPolicy? _retry;

    public AgentModelClientFactory(HttpClient? http = null, AgentRetryPolicy? retry = null)
    {
        _http = http ?? SharedHttp;
        _retry = retry;
    }

    public IAgentModelClient Create(AgentProfile profile, AiCredential credential) => Adapter(profile, credential);

    public Task<AgentModelListing> ListModelsAsync(AgentProfile profile, AiCredential credential, CancellationToken token) =>
        Adapter(profile, credential).ListModelsAsync(token);

    private AgentHttpAdapter Adapter(AgentProfile profile, AiCredential credential) => profile.Kind switch
    {
        AgentProviderKinds.Anthropic => new AnthropicAgentClient(_http, profile, credential, _retry),
        AgentProviderKinds.Gemini => new GeminiAgentClient(_http, profile, credential, _retry),
        AgentProviderKinds.OpenAi => new OpenAiAgentClient(_http, profile, credential, _retry),
        AgentProviderKinds.Ollama => new OllamaAgentClient(_http, profile, credential, _retry),
        _ => throw new NotSupportedException($"Unknown provider kind '{profile.Kind}' (profile '{profile.Name}')."),
    };
}
