using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UnshackledWord.Application.Features.GrammarForms.FormFill;

/// <summary>Package and answer of the AI mode <c>form-fill</c> (roadmap 0037.11): one call per lemma group, one form (or null) per empty slot.</summary>
public static class FormFillPackage
{
    public const string UserIntro =
        "Fill the empty slots of this package: answer once per slot with its form, or null when you are not sure or the word has no such form; where a slot has a `problem`, "
        + "your earlier answer broke that rule: answer again and fix it, or answer null. Reply with the JSON object of the schema and nothing else.";

    private static readonly JsonSerializerOptions Options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// Package JSON <c>{"lemmaKey":"G3089 λύω","lemma":"λύω","language":"grc","partOfSpeech":"verb","meaning":"lösen","forms":[{"code":"V-AAI-3S","label":"…","form":"ἔλυσεν"}],
    /// "additions":[…],"slots":[{"code":"V-PAI-1P","label":"…","problem":"…"}]}</c>; <c>problem</c> only on the second call.
    /// </summary>
    public static string Build(FormFillGroupPlan plan, IEnumerable<(FormFillSlot Slot, string? Problem)> slots) =>
        JsonSerializer.Serialize(new
        {
            lemmaKey = plan.Group.LemmaKey,
            lemma = plan.Group.Lemma,
            language = plan.Group.Language,
            partOfSpeech = plan.Group.PartOfSpeech,
            meaning = string.IsNullOrWhiteSpace(plan.Group.GlossDe) ? plan.Group.Gloss : plan.Group.GlossDe,
            forms = plan.Attested.Select(f => new { code = f.Code, label = f.Label, form = f.Form }).ToList(),
            additions = plan.Additions.Count == 0 ? null : plan.Additions.Select(f => new { code = f.Code, label = f.Label, form = f.Form }).ToList(),
            slots = slots.Select(s => new { code = s.Slot.Code, label = s.Slot.Label, problem = s.Problem }).ToList(),
        }, Options);

    public static string UserMessage(string packageJson) => UserIntro + "\n\n" + packageJson;

    /// <summary>The answers in answer order; throws <see cref="JsonException"/> for a broken answer. Entries without a string code are ignored; a missing or non-string form is null.</summary>
    public static List<FormFillAnswer> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);

        if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("slots", out var slots) || slots.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("No slots array.");
        }

        var result = new List<FormFillAnswer>();

        foreach (var item in slots.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String)
            {
                var form = item.TryGetProperty("form", out var f) && f.ValueKind == JsonValueKind.String ? f.GetString() : null;
                result.Add(new FormFillAnswer(code.GetString()!.Trim(), form));
            }
        }

        return result;
    }

    /// <summary>Rough token count (4 characters per token), the rule of the other agent modes.</summary>
    public static long EstimateTokens(string text) => (text.Length + 3) / 4;

    /// <summary>Output estimate: about 25 tokens per slot (code, form, JSON overhead; Greek forms take several tokens) plus the envelope.</summary>
    public static long EstimateOutputTokens(int slots) => 20 + 25L * slots;

    /// <summary>Tokens of the user message of a group: the real package.</summary>
    public static long EstimatePackageTokens(FormFillGroupPlan plan) =>
        EstimateTokens(UserMessage(Build(plan, plan.Slots.Select(s => (s, (string?)null)))));
}
