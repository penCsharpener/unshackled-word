namespace UnshackledWord.Application.Features.GrammarForms.Glosses;

/// <summary>Status of a <c>LemmaFormGlosses</c> row (roadmap 0037.7).</summary>
public static class FormGlossStatus
{
    public const string Proposed = "proposed";
    public const string Confirmed = "confirmed";
    public const string Rejected = "rejected";
}

/// <summary>Source of a <c>LemmaFormGlosses</c> row.</summary>
public static class FormGlossSource
{
    public const string Ai = "ai";
    public const string Human = "human";
}

/// <summary>One code (and Hebrew suffix) of a lemma group to gloss, with its decoded German label and one example spelling.</summary>
public sealed record FormGlossCode(string Code, string Suffix, string Label, string Example)
{
    /// <summary>The identity of a gloss inside its group: code plus suffix (empty for Greek).</summary>
    public string Id => Suffix.Length == 0 ? Code : Code + "|" + Suffix;
}

/// <summary>One package of a <c>form-gloss</c> run: a lemma group with its German context and the codes without gloss.</summary>
public sealed record FormGlossGroupPlan(
    string LemmaKey,
    string Lemma,
    string Language,
    string PartOfSpeech,
    IReadOnlyList<string> Meanings,
    string? GermanDefinition,
    IReadOnlyList<FormGlossCode> Codes);

/// <summary>A gloss a run proposes; written only where no confirmed or human gloss exists.</summary>
public sealed record FormGlossProposal(string LemmaKey, string Code, string Suffix, string Gloss, int AgentRunId, int UserId);

/// <summary>One row of the selection query: a code of a group that still needs a gloss (decoded columns of <c>LemmaForms</c>).</summary>
public sealed class FormGlossCandidateRow
{
    public string LemmaKey { get; init; } = string.Empty;
    public string Lemma { get; init; } = string.Empty;
    public string Language { get; init; } = string.Empty;
    public string PartOfSpeech { get; init; } = string.Empty;
    public string BaseStrongs { get; init; } = string.Empty;
    public long Frequency { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Suffix { get; init; } = string.Empty;
    public string ParadigmGroup { get; init; } = string.Empty;
    public string? Tense { get; init; }
    public string? Voice { get; init; }
    public string? Mood { get; init; }
    public string? Person { get; init; }
    public string? Number { get; init; }
    public string? Gender { get; init; }
    public string? Case { get; init; }
    public string? Degree { get; init; }
    public string? Stem { get; init; }
    public string? HebrewForm { get; init; }
    public string? State { get; init; }
    public string Form { get; init; } = string.Empty;

    /// <summary>Accepted German vocab meanings of the base Strong's number, joined by U+001F (most common first).</summary>
    public string? Meanings { get; init; }

    /// <summary>The German Strong's definition (approved, else proposed) of the base number.</summary>
    public string? GermanDefinition { get; init; }
}
