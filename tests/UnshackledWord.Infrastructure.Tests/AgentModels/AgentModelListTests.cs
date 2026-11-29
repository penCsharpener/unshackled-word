using System.Net;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Infrastructure.AgentModels;
using static UnshackledWord.Infrastructure.Tests.AgentModels.AgentModelTestData;

namespace UnshackledWord.Infrastructure.Tests.AgentModels;

/// <summary>Roadmap 0032.7: the key test lists the account's models with one GET per provider kind, authorised and redacted like a run.</summary>
public class AgentModelListTests
{
    private static Task<AgentModelListing> List(FakeHttp http, string kind, string baseUrl, AiCredential? credential = null) =>
        new AgentModelClientFactory(http.Client(), AgentRetryPolicy.Immediate).ListModelsAsync(Profile(kind, baseUrl), credential ?? Credential(), CancellationToken.None);

    [Theory]
    [InlineData(AgentProviderKinds.Ollama, "https://ollama.com", """{"models":[{"name":"gemma4:31b","model":"gemma4:31b"},{"name":"qwen9:32b"}]}""", "https://ollama.com/api/tags", "Authorization", "Bearer secret-key")]
    [InlineData(AgentProviderKinds.OpenAi, "https://api.openai.com/v1", """{"object":"list","data":[{"id":"gemma4:31b"},{"id":"qwen9:32b"}]}""", "https://api.openai.com/v1/models", "Authorization", "Bearer secret-key")]
    [InlineData(AgentProviderKinds.Anthropic, "https://api.anthropic.com", """{"data":[{"id":"gemma4:31b","type":"model"},{"id":"qwen9:32b"}],"has_more":false}""", "https://api.anthropic.com/v1/models?limit=1000", "x-api-key", "secret-key")]
    [InlineData(AgentProviderKinds.Gemini, "https://generativelanguage.googleapis.com", """{"models":[{"name":"models/gemma4:31b"},{"name":"models/qwen9:32b"}]}""", "https://generativelanguage.googleapis.com/v1beta/models?pageSize=1000", "x-goog-api-key", "secret-key")]
    public async Task ListModels_ShouldGetTheProvidersModelList_WithTheRunsAuthHeader(string kind, string baseUrl, string answer, string url, string header, string value)
    {
        var http = new FakeHttp().Ok(answer);

        var listing = await List(http, kind, baseUrl);

        listing.Status.ShouldBe(AgentModelListStatus.Ok);
        listing.Tags.ShouldBe(["gemma4:31b", "qwen9:32b"]);
        var request = http.Requests.ShouldHaveSingleItem("one call, no retry, no tokens spent");
        request.Url.ShouldBe(url);
        request.Body.ShouldBeNull("a GET without body");
        request.Headers[header].ShouldBe(value);
        request.Headers.Values.ShouldNotContain(v => v.Contains("operator-key-not-for-this-run"));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, AgentModelListStatus.Rejected)]
    [InlineData(HttpStatusCode.Forbidden, AgentModelListStatus.Rejected)]
    [InlineData(HttpStatusCode.InternalServerError, AgentModelListStatus.Unreachable)]
    [InlineData(HttpStatusCode.NotFound, AgentModelListStatus.Unreachable)]
    public async Task ListModels_ShouldMapTheStatus_AndRedactAnEchoedKey_WithoutRetrying(HttpStatusCode code, AgentModelListStatus expected)
    {
        var http = new FakeHttp().Add(code, """{"error":"invalid key secret-key (Bearer secret-key)"}""");

        var listing = await List(http, AgentProviderKinds.Ollama, "https://ollama.com");

        listing.Status.ShouldBe(expected);
        listing.StatusCode.ShouldBe((int)code);
        listing.Tags.ShouldBeEmpty();
        listing.Error!.ShouldNotContain(Key);
        listing.Error.ShouldContain(SecretRedactor.Mask);
        http.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task ListModels_ShouldBeUnreachable_WhenTheAnswerIsNoJson()
    {
        var listing = await List(new FakeHttp().Ok("<html>secret-key</html>"), AgentProviderKinds.Ollama, "https://ollama.com");

        listing.Status.ShouldBe(AgentModelListStatus.Unreachable);
        listing.Error!.ShouldNotContain(Key);
    }

    [Fact]
    public async Task ListModels_ShouldSendNoAuthHeader_ForAKeylessLocalProfile()
    {
        var http = new FakeHttp().Ok("""{"models":[]}""");

        var listing = await List(http, AgentProviderKinds.Ollama, "http://localhost:11434", AiCredential.None);

        listing.Status.ShouldBe(AgentModelListStatus.Ok);
        http.Requests.Single().Headers.ShouldNotContainKey("Authorization");
    }
}
