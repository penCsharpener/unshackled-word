using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UnshackledWord.Application.Features.GrammarForms.Glosses;

/// <summary>One answered gloss: the code and suffix the model returned (suffix empty when it left it out).</summary>
public sealed record FormGlossAnswer(string Code, string Suffix, string Gloss);

/// <summary>Package and answer of the AI mode <c>form-gloss</c> (roadmap 0037.7): one call per lemma group, one gloss per code.</summary>
public static class FormGlossPackage
{
    public const string UserIntro =
        "Write one German gloss for every form of this package. Answer once per code (with its suffix, when given); where a form has a `problem`, your earlier answer broke that rule: answer again and fix it. "
        + "Reply with the JSON object of the schema and nothing else.";

    /// <summary>At most this many meanings and characters of the German definition go into a package.</summary>
    public const int MaxMeanings = 6;

    public const int MaxDefinitionLength = 600;

    private static readonly JsonSerializerOptions Options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// Groups the candidate rows (ordered by frequency) into plans: one per lemma group, codes in row order, the first row of a code (most frequent spelling) as example.
    /// </summary>
    public static List<FormGlossGroupPlan> Plans(IEnumerable<FormGlossCandidateRow> rows)
    {
        var plans = new List<FormGlossGroupPlan>();

        foreach (var group in rows.GroupBy(r => r.LemmaKey))
        {
            var first = group.First();
            var codes = group
                .GroupBy(r => (r.Code, r.Suffix))
                .Select(g => g.First())
                .Select(r => new FormGlossCode(r.Code, r.Suffix, FormGlossLabel.For(r), r.Form))
                .ToList();
            var meanings = (first.Meanings ?? string.Empty).Split('\u001F', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.Ordinal)
                .Take(MaxMeanings)
                .ToList();
            var definition = string.IsNullOrWhiteSpace(first.GermanDefinition) ? null : first.GermanDefinition.Trim();

            if (definition is { Length: > MaxDefinitionLength })
            {
                definition = definition[..MaxDefinitionLength] + " …";
            }

            plans.Add(new FormGlossGroupPlan(first.LemmaKey, first.Lemma, first.Language, first.PartOfSpeech, meanings, definition, codes));
        }

        return plans;
    }

    /// <summary>
    /// Package JSON <c>{"lemmaKey":"G3089 λύω","lemma":"λύω","language":"grc","partOfSpeech":"verb","meanings":[…],"germanDefinition":"…","forms":[{"code":"V-AAI-3S","label":"…","example":"ἔλυσεν","problem":"…"}]}</c>;
    /// <c>suffix</c> only for Hebrew suffix forms, <c>problem</c> only on the second call.
    /// </summary>
    public static string Build(FormGlossGroupPlan plan, IEnumerable<(FormGlossCode Code, string? Problem)> forms) =>
        JsonSerializer.Serialize(new
        {
            lemmaKey = plan.LemmaKey,
            lemma = plan.Lemma,
            language = plan.Language,
            partOfSpeech = plan.PartOfSpeech,
            meanings = plan.Meanings,
            germanDefinition = plan.GermanDefinition,
            forms = forms.Select(f => new
            {
                code = f.Code.Code,
                suffix = f.Code.Suffix.Length == 0 ? null : f.Code.Suffix,
                label = f.Code.Label,
                example = f.Code.Example,
                problem = f.Problem,
            }).ToList(),
        }, Options);

    public static string UserMessage(string packageJson) => UserIntro + "\n\n" + packageJson;

    /// <summary>The answered glosses in answer order; throws <see cref="JsonException"/> for a broken answer. Entries without string code and gloss are ignored.</summary>
    public static List<FormGlossAnswer> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);

        if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("glosses", out var glosses) || glosses.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("No glosses array.");
        }

        var result = new List<FormGlossAnswer>();

        foreach (var item in glosses.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object
                && item.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String
                && item.TryGetProperty("gloss", out var gloss) && gloss.ValueKind == JsonValueKind.String)
            {
                var suffix = item.TryGetProperty("suffix", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString()!.Trim() : string.Empty;
                result.Add(new FormGlossAnswer(code.GetString()!.Trim(), suffix, gloss.GetString()!));
            }
        }

        return result;
    }

    /// <summary>Rough token count (4 characters per token), the rule of the other agent modes.</summary>
    public static long EstimateTokens(string text) => (text.Length + 3) / 4;

    /// <summary>Output estimate: about 25 tokens per gloss (code, gloss and JSON overhead) plus the envelope.</summary>
    public static long EstimateOutputTokens(int codes) => 20 + 25L * codes;

    /// <summary>Tokens of the user message of a group: the real package.</summary>
    public static long EstimatePackageTokens(FormGlossGroupPlan plan) =>
        EstimateTokens(UserMessage(Build(plan, plan.Codes.Select(c => (c, (string?)null)))));
}
