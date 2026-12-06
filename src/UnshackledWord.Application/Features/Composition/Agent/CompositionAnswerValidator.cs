using System.Text.Json;
using UnshackledWord.Application.Features.Vocab;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.Models.Vocab;

namespace UnshackledWord.Application.Features.Composition.Agent;

/// <summary>One answered part (not yet validated): a lexicon key or a form without an entry, its kind and the model's hedge.</summary>
public sealed record CompositionAnswerPart(string Kind, string? Key, string? Form, int? Position, bool Hedged);

/// <summary>An answered entry (not yet validated). <see cref="Note"/> is the short evidence or reason.</summary>
public sealed record CompositionAnswerRow(string Key, string Outcome, string Confidence, IReadOnlyList<CompositionAnswerPart> Parts, string? Note);

/// <summary>The parsed answer: the usable rows and the problems of rows that were dropped (unknown or duplicate key, not an object).</summary>
public sealed record CompositionParsedAnswer(IReadOnlyList<CompositionAnswerRow> Rows, IReadOnlyList<string> Problems);

public enum CompositionVerdictKind
{
    /// <summary>The answer may be written as a proposal (<see cref="CompositionVerdict.Plan"/> is set).</summary>
    Accept,

    /// <summary>Nothing to write: the entry has a human set, or the answer repeats the confirmed set, or the model only said unknown over a confirmed set.</summary>
    Dropped,

    /// <summary>A rule is broken (invented key, wrong form, stem not last ...): not written, asked once more with the reason, then listed in the run report.</summary>
    Rejected,

    /// <summary>Well-formed but unsure, outside the candidates or contradicting a confirmed set: not written, listed in the run report for the maintainer.</summary>
    Flagged,
}

/// <summary>A part of an accepted answer, ready to become a proposed link row.</summary>
public sealed record CompositionPlanPart(int Position, string? ComponentKey, string? ComponentForm, string Kind, bool Hedged);

/// <summary>What an accepted answer writes: the proposed check outcome, its parts (only for <c>links</c>) and the note stored on the check row.</summary>
public sealed record CompositionPlan(string Outcome, IReadOnlyList<CompositionPlanPart> Parts, string? Note);

public sealed record CompositionVerdict(CompositionVerdictKind Kind, string? Reason = null, CompositionPlan? Plan = null);

/// <summary>A lexicon row as the validator needs it: the key and the lexicon language.</summary>
public sealed record CompositionLexiconKey(string Key, int LanguageId);

/// <summary>The lookups the validator needs, built once per run: the lexicon keys with their language and the confirmed components per parent (for the cycle check).</summary>
public sealed class CompositionValidationContext
{
    private readonly Dictionary<string, int> _languages;
    private readonly Dictionary<string, IReadOnlyList<string>> _confirmed;

    public CompositionValidationContext(IEnumerable<CompositionLexiconKey> lexicon, IReadOnlyDictionary<string, IReadOnlyList<string>>? confirmedComponents = null)
    {
        _languages = lexicon.GroupBy(l => l.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().LanguageId, StringComparer.Ordinal);
        _confirmed = confirmedComponents?.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal) ?? [];
    }

    public bool TryLanguage(string key, out int languageId) => _languages.TryGetValue(key, out languageId);

    /// <summary>Records the confirmed components of a parent a writer has just stored (so a later check of the same run sees them); replaces the earlier ones.</summary>
    public void SetConfirmed(string parent, IReadOnlyList<string> components) => _confirmed[parent] = components;

    /// <summary>True when <paramref name="target"/> can be reached from <paramref name="start"/> through confirmed links (a new link to it would close a cycle).</summary>
    public bool Reaches(string start, string target)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        stack.Push(start);

        while (stack.Count > 0)
        {
            var current = stack.Pop();

            if (current == target)
            {
                return true;
            }

            if (seen.Add(current) && _confirmed.TryGetValue(current, out var next))
            {
                foreach (var key in next)
                {
                    stack.Push(key);
                }
            }
        }

        return false;
    }
}

/// <summary>
/// The rules of run mode <c>composition</c> (roadmap 0034.8, docs/roadmaps/0034-word-composition/06-ai-mode.md). Pure: the caller loads the lookups and writes the
/// accepted plans as proposals. Precision over coverage: an answer that is unsure (<c>low</c>), names a key outside the candidates the package sent, or
/// contradicts a confirmed set is flagged, not written; an invented, self-referencing or malformed answer is rejected (asked once more, then listed).
/// </summary>
public static class CompositionAnswerValidator
{
    public const int MaxNoteLength = 300;
    public const int MinHebrewRootLetters = 2;
    public const int MaxHebrewRootLetters = 4;

    /// <summary>Greek prefixes without an entry (the closed form table; the same forms the text parse writes as form-only parts).</summary>
    public static readonly IReadOnlyList<string> GreekPrefixForms = ["ἀ-", "δυσ-", "ἀρχι-", "ἡμι-", "νη-", "ἀμφί-"];

    /// <summary>The entry of the prefix εὐ-, the one prefix that is not a proper preposition but has a key.</summary>
    public const string EuPrefixKey = "G2095";

    private static readonly string[] OutcomeValues = [StrongsComposition.Links, StrongsComposition.Primitive, StrongsComposition.Foreign, StrongsComposition.Unknown];

    private static readonly HashSet<string> NormalizedPrefixForms = GreekPrefixForms.Select(f => VocabText.Normalize(f.TrimEnd('-'))).ToHashSet(StringComparer.Ordinal);

    public static CompositionVerdict Check(CompositionInput entry, CompositionAnswerRow answer, CompositionValidationContext context)
    {
        if (entry.Existing?.Source == StrongsComposition.SourceHuman)
        {
            return new CompositionVerdict(CompositionVerdictKind.Dropped, "The entry has a human set.");
        }

        if (!answer.Key.Equals(entry.Key, StringComparison.Ordinal))
        {
            return Rejected($"The answer key {answer.Key} is not the entry {entry.Key}.");
        }

        var outcome = answer.Outcome.Trim();

        if (!OutcomeValues.Contains(outcome, StringComparer.Ordinal))
        {
            return Rejected($"outcome must be links, primitive, foreign or unknown, got '{answer.Outcome}'.");
        }

        if (answer.Note is { Length: > MaxNoteLength })
        {
            return Rejected($"note is {answer.Note.Length} characters long, at most {MaxNoteLength} are allowed.");
        }

        if (outcome != StrongsComposition.Links)
        {
            if (answer.Parts.Count > 0)
            {
                return Rejected($"Outcome {outcome} has no parts.");
            }
        }
        else if (CheckLinks(entry, answer, context) is { } problem)
        {
            return problem;
        }

        var plan = new CompositionPlan(outcome, outcome == StrongsComposition.Links ? ToParts(answer.Parts) : [], answer.Note);

        if (answer.Confidence.Equals("low", StringComparison.OrdinalIgnoreCase))
        {
            return Flag("The model marked the answer as low confidence.", answer);
        }

        // unknown is the model's "I do not know": a proposal that only says so is useless, and it must never replace what a source already knows
        if (entry.Existing is { } existing)
        {
            if (outcome == StrongsComposition.Unknown || Same(existing, plan))
            {
                return new CompositionVerdict(CompositionVerdictKind.Dropped, outcome == StrongsComposition.Unknown ? "unknown over a confirmed set." : $"Agrees with the confirmed {existing.Source} set.");
            }

            return Flag($"Contradicts the confirmed {existing.Source} set ({existing.Outcome}).", answer);
        }

        return new CompositionVerdict(CompositionVerdictKind.Accept, null, plan);
    }

    private static CompositionVerdict? CheckLinks(CompositionInput entry, CompositionAnswerRow answer, CompositionValidationContext context)
    {
        if (answer.Parts.Count == 0)
        {
            return Rejected("Outcome links needs at least one part.");
        }

        if (string.IsNullOrWhiteSpace(answer.Note))
        {
            return Rejected("Outcome links needs a short note with the evidence.");
        }

        var greek = CompositionLanguage.IsGreek(entry.LanguageId);
        var allowed = entry.AllowedKeys;
        var stemIndex = -1;
        var outside = new List<string>();

        for (var i = 0; i < answer.Parts.Count; i++)
        {
            var part = answer.Parts[i];

            if (part.Position is { } position && position != i + 1)
            {
                return Rejected($"Positions must run 1..{answer.Parts.Count} in order; part {i + 1} has position {position}.");
            }

            if (!StrongsComposition.Kinds.Contains(part.Kind, StringComparer.Ordinal))
            {
                return Rejected($"Part {i + 1}: kind '{part.Kind}' is not one of {string.Join(", ", StrongsComposition.Kinds)}.");
            }

            if (KindFitsLanguage(part.Kind, greek) is { } kindProblem)
            {
                return Rejected($"Part {i + 1}: {kindProblem}");
            }

            if (part.Kind == StrongsComposition.KindStem)
            {
                if (stemIndex >= 0)
                {
                    return Rejected("There is more than one stem.");
                }

                stemIndex = i;
            }

            var problem = part.Key is not null && part.Form is not null
                ? $"Part {i + 1} has a key and a form; give only one."
                : part.Key is not null ? CheckKey(entry, part, i + 1, context, outside, allowed)
                : part.Form is not null ? CheckForm(part, i + 1, greek)
                : $"Part {i + 1} has neither a key nor a form.";

            if (problem is not null)
            {
                return Rejected(problem);
            }
        }

        if (stemIndex >= 0 && stemIndex != answer.Parts.Count - 1)
        {
            // with the stem last, every prefix stands before it
            return Rejected("The stem must be the last part, after the prefixes.");
        }

        if (outside.Count > 0)
        {
            return Flag($"{string.Join(", ", outside)} not among the candidates of the package.", answer);
        }

        return null;
    }

    private static string? KindFitsLanguage(string kind, bool greek) => kind switch
    {
        StrongsComposition.KindPrefix or StrongsComposition.KindStem or StrongsComposition.KindCompoundPart when !greek => $"{kind} is for Greek words only.",
        StrongsComposition.KindRoot when greek => "root is for Hebrew and Aramaic words only.",
        _ => null,
    };

    private static string? CheckKey(CompositionInput entry, CompositionAnswerPart part, int number, CompositionValidationContext context, List<string> outside, IReadOnlySet<string> allowed)
    {
        var key = part.Key!;

        if (!StrongsComposition.IsValidKey(key))
        {
            return $"Part {number}: '{key}' is not a Strong's key (G1909, H1254A).";
        }

        if (key == entry.Key)
        {
            return $"Part {number}: the entry cannot be a part of itself.";
        }

        if (!context.TryLanguage(key, out var languageId))
        {
            return $"Part {number}: key {key} does not exist in the lexicon.";
        }

        if (!LanguageFits(part.Kind, entry.LanguageId, languageId))
        {
            return $"Part {number}: a {part.Kind} of a {Name(entry.LanguageId)} word cannot be the {Name(languageId)} word {key}.";
        }

        if (part.Kind == StrongsComposition.KindPrefix && !VocabRootPrefill.IsPrepositionKey(key) && key != EuPrefixKey)
        {
            return $"Part {number}: prefix key {key} is not in the preposition table.";
        }

        if (context.Reaches(key, entry.Key))
        {
            return $"Part {number}: {key} is itself formed from {entry.Key} (cycle).";
        }

        if (!allowed.Contains(key))
        {
            outside.Add(key);
        }

        return null;
    }

    /// <summary>Same lexicon language, except Aramaic roots may be Hebrew and <c>borrowedFrom</c> may name any language.</summary>
    private static bool LanguageFits(string kind, int entryLanguage, int componentLanguage) =>
        kind == StrongsComposition.KindBorrowedFrom
        || entryLanguage == componentLanguage
        || (kind == StrongsComposition.KindRoot && entryLanguage == CompositionLanguage.Aramaic && componentLanguage == CompositionLanguage.Hebrew);

    private static string Name(int languageId) => languageId switch
    {
        CompositionLanguage.Greek => "Greek",
        CompositionLanguage.Aramaic => "Aramaic",
        _ => "Hebrew",
    };

    private static string? CheckForm(CompositionAnswerPart part, int number, bool greek)
    {
        var form = part.Form!.Trim();

        if (part.Kind == StrongsComposition.KindPrefix && greek)
        {
            return NormalizedPrefixForms.Contains(VocabText.Normalize(form.TrimEnd('-')))
                ? null
                : $"Part {number}: prefix form '{form}' is not in the closed table ({string.Join(" ", GreekPrefixForms)}); use a key for a preposition.";
        }

        if (part.Kind == StrongsComposition.KindRoot && !greek)
        {
            var letters = VocabRootPrefill.Consonants(form);

            if (form.Any(c => c is not (>= '֐' and <= '׿')) || letters.Length is < MinHebrewRootLetters or > MaxHebrewRootLetters)
            {
                return $"Part {number}: root letters '{form}' must be {MinHebrewRootLetters} to {MaxHebrewRootLetters} Hebrew consonants.";
            }

            return null;
        }

        return $"Part {number}: a {part.Kind} needs a key; only Greek prefixes and Hebrew roots may be a form.";
    }

    private static List<CompositionPlanPart> ToParts(IReadOnlyList<CompositionAnswerPart> parts) =>
        parts.Select((p, i) => new CompositionPlanPart(i + 1, p.Key, p.Form is null ? null : NormalForm(p), p.Kind, p.Hedged)).ToList();

    private static string NormalForm(CompositionAnswerPart part) =>
        part.Kind == StrongsComposition.KindRoot ? VocabRootPrefill.Consonants(part.Form!) : part.Form!.Trim();

    /// <summary>The same outcome and the same parts (key or form, kind) in the same order.</summary>
    private static bool Same(CompositionExistingSet existing, CompositionPlan plan) =>
        existing.Outcome == plan.Outcome
        && existing.Parts.Count == plan.Parts.Count
        && existing.Parts.Zip(plan.Parts).All(x => x.First.Kind == x.Second.Kind && x.First.ComponentKey == x.Second.ComponentKey
            && (x.First.ComponentForm is null ? x.Second.ComponentForm is null : x.Second.ComponentForm is not null && VocabText.Normalize(x.First.ComponentForm) == VocabText.Normalize(x.Second.ComponentForm)));

    private static CompositionVerdict Rejected(string reason) => new(CompositionVerdictKind.Rejected, reason);

    private static CompositionVerdict Flag(string reason, CompositionAnswerRow answer) =>
        new(CompositionVerdictKind.Flagged, string.IsNullOrWhiteSpace(answer.Note) ? reason : $"{reason} Note: {answer.Note}");
}

/// <summary>Reads the model's reply (JSON text) into <see cref="CompositionAnswerRow"/>s; the rules are the validator's.</summary>
public static class CompositionAnswerParser
{
    /// <summary>Rows with an unknown or duplicate entry key are dropped and listed in <see cref="CompositionParsedAnswer.Problems"/>. Throws <see cref="JsonException"/> for invalid JSON.</summary>
    public static CompositionParsedAnswer Parse(string json, IReadOnlyCollection<string> packageKeys)
    {
        var keys = packageKeys.ToHashSet(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var rows = new List<CompositionAnswerRow>();
        var problems = new List<string>();

        using var doc = JsonDocument.Parse(json);

        if (!doc.RootElement.TryGetProperty("answers", out var answers) || answers.ValueKind != JsonValueKind.Array)
        {
            return new CompositionParsedAnswer(rows, ["The reply has no answers array."]);
        }

        foreach (var row in answers.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object || Text(row, "key") is not { } key)
            {
                problems.Add("An answer without a key was dropped.");

                continue;
            }

            if (!keys.Contains(key))
            {
                problems.Add($"{key} is not an entry of the package.");

                continue;
            }

            if (!seen.Add(key))
            {
                problems.Add($"{key} was answered more than once; the later answer was dropped.");

                continue;
            }

            var parts = row.TryGetProperty("parts", out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Select(ToPart).ToList()
                : [];

            rows.Add(new CompositionAnswerRow(key, Text(row, "outcome") ?? string.Empty, Text(row, "confidence") ?? "high", parts, Text(row, "note")));
        }

        return new CompositionParsedAnswer(rows, problems);
    }

    private static CompositionAnswerPart ToPart(JsonElement part) =>
        part.ValueKind == JsonValueKind.Object
            ? new CompositionAnswerPart(
                Text(part, "kind") ?? string.Empty,
                Text(part, "key"),
                Text(part, "form"),
                part.TryGetProperty("position", out var position) && position.ValueKind == JsonValueKind.Number && position.TryGetInt32(out var number) ? number : null,
                part.TryGetProperty("hedged", out var hedged) && hedged.ValueKind == JsonValueKind.True)
            : new CompositionAnswerPart(string.Empty, null, null, null, false);

    private static string? Text(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { } text && !string.IsNullOrWhiteSpace(text)
            ? text.Trim()
            : null;
}
