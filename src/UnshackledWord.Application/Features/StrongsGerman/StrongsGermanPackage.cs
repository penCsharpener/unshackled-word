using System.Text.Encodings.Web;
using System.Text.Json;

namespace UnshackledWord.Application.Features.StrongsGerman;

/// <summary>Package and answer of the AI mode <c>strongs-german</c> (roadmap 0036.2): one call per Strong's entry, a few texts each.</summary>
public static class StrongsGermanPackage
{
    public const string UserIntro =
        "Translate every text of this package from English to German. Answer once per kind; where a text has a `problem`, your earlier answer broke that rule: translate again and fix it. "
        + "Reply with the JSON object of the schema and nothing else.";

    private static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Package JSON <c>{"strongs":"H1254A","texts":[{"kind":"lexicon","english":"…","problem":"…"}]}</c>; <c>problem</c> only on the second call.</summary>
    public static string Build(string strongs, IEnumerable<(StrongsGermanSource Source, string? Problem)> items) =>
        JsonSerializer.Serialize(new
        {
            strongs,
            texts = items.Select(i => new { kind = i.Source.Kind, english = i.Source.English, problem = i.Problem }).ToList(),
        }, new JsonSerializerOptions(Options) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });

    public static string UserMessage(string packageJson) => UserIntro + "\n\n" + packageJson;

    /// <summary>The German text per kind (first answer wins); throws <see cref="JsonException"/> for a broken answer. Unknown or non-string entries are ignored.</summary>
    public static Dictionary<string, string> Parse(string json)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        using var document = JsonDocument.Parse(json);

        if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("texts", out var texts) || texts.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("No texts array.");
        }

        foreach (var item in texts.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object
                && item.TryGetProperty("kind", out var kind) && kind.ValueKind == JsonValueKind.String
                && item.TryGetProperty("german", out var german) && german.ValueKind == JsonValueKind.String)
            {
                result.TryAdd(kind.GetString()!, german.GetString()!);
            }
        }

        return result;
    }

    /// <summary>Rough token count (4 characters per token), the rule of the other agent modes.</summary>
    public static long EstimateTokens(string text) => (text.Length + 3) / 4;

    /// <summary>Output estimate: German is about 1.5 times as long as the English, plus JSON overhead per text.</summary>
    public static long EstimateOutputTokens(IEnumerable<StrongsGermanSource> sources) =>
        sources.Sum(s => (long)Math.Ceiling(EstimateTokens(s.English) * 1.5) + 20);
}
