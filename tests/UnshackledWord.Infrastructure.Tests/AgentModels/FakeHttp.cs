using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;

namespace UnshackledWord.Infrastructure.Tests.AgentModels;

/// <summary>Returns canned responses in order and records every request (url, headers, JSON body).</summary>
public sealed class FakeHttp : HttpMessageHandler
{
    private readonly Queue<Func<HttpResponseMessage>> _responses = new();

    public List<RecordedRequest> Requests { get; } = [];

    public FakeHttp Ok(string json) => Add(HttpStatusCode.OK, json);

    public FakeHttp Add(HttpStatusCode status, string body, Action<HttpResponseMessage>? configure = null)
    {
        _responses.Enqueue(() =>
        {
            var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            configure?.Invoke(response);

            return response;
        });

        return this;
    }

    public HttpClient Client() => new(this);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(request.RequestUri!.ToString(), request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase), body is null ? null : JsonNode.Parse(body)!.AsObject()));

        return _responses.Count > 0 ? _responses.Dequeue()() : new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("no more canned responses") };
    }
}

public sealed record RecordedRequest(string Url, Dictionary<string, string> Headers, JsonObject? Body);

public static class AgentModelTestData
{
    public const string Answer = """{"packageId":"p1","verses":[{"v":"v1","links":[["g1","s1"]],"added":[],"lemmas":[],"parts":[],"unmapped":[]}]}""";

    public const string Key = "secret-key";

    /// <summary>A profile with an operator key that the adapters must never use: only the run's <see cref="AiCredential"/> authorises.</summary>
    public static AgentProfile Profile(string kind, string baseUrl, string schemaMode = AgentSchemaModes.Schema) => new()
    {
        Name = "test",
        Kind = kind,
        BaseUrl = baseUrl,
        OperatorKey = AiSecret.From("operator-key-not-for-this-run"),
        Model = "m1",
        SchemaMode = schemaMode,
    };

    /// <summary>An own key of user 7 (row 3); <c>null</c> gives <see cref="AiCredential.None"/>.</summary>
    public static AiCredential Credential(string? key = Key) =>
        key is null ? AiCredential.None : AiCredential.Own(AiSecret.From(key), 7, 3, new DateTime(2026, 11, 29, 0, 0, 0, DateTimeKind.Utc));

    public static AgentModelRequest Request(IReadOnlyList<AgentModelTurn>? turns = null) => new()
    {
        Model = "m1",
        StaticPrefix = "PREFIX",
        PackageJson = """{"packageId":"p1"}""",
        JsonSchema = AgentAnswerSchema.Json,
        MaxOutputTokens = 1234,
        Turns = turns ?? [],
    };
}
