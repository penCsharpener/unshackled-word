using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>Values of <c>LemmaForms."Corpus"</c>.</summary>
public static class LemmaFormCorpus
{
    public const string Nt = "nt";
    public const string Ot = "ot";
    public const string Lxx = "lxx";
    public const string Added = "added";
}

/// <summary>Values of <c>LemmaForms."Status"</c>.</summary>
public static class LemmaFormStatus
{
    public const string Confirmed = "confirmed";
    public const string Proposed = "proposed";
}

/// <summary>One distinct surface spelling of the Greek NT words (SQL group-by over <c>StepGreekWords</c>) with its number of words.</summary>
public sealed record GreekWordFormSource(string Strongs, string Lemma, string LemmaNoDiacritics, string Code, string Greek, int Occurrences);

/// <summary>Transliteration and gloss of a disambiguated Strong's number (<c>StepStrongsLexicon</c>, else the most frequent word gloss).</summary>
public sealed record LemmaLexiconEntry(string Strongs, string Transliteration, string Gloss);

/// <summary>A row of <c>LemmaFormGroups</c> before insert.</summary>
public sealed record LemmaFormGroupRow(
    string Language,
    string LemmaKey,
    string BaseStrongs,
    string Lemma,
    string LemmaNoDiacritics,
    string Transliteration,
    string Gloss,
    string PartOfSpeech,
    IReadOnlyList<string> Variants,
    int CountNt,
    int CountOt = 0,
    int CountLxxConfirmed = 0,
    int CountLxxProposed = 0);

/// <summary>A row of <c>LemmaForms</c> before insert; <see cref="LemmaKey"/> points to its group.</summary>
public sealed record LemmaFormRow(
    string LemmaKey,
    string Strongs,
    string Corpus,
    string Status,
    string Code,
    string ParadigmGroup,
    MorphologyKeys Keys,
    string? Suffix,
    string Form,
    string FormKey,
    IReadOnlyList<string> Spellings,
    int Occurrences);

/// <summary>What a rebuild writes; <see cref="SkippedWords"/> counts words whose code or form could not be used (precision over coverage).</summary>
public sealed record GrammarFormsBuild(IReadOnlyList<LemmaFormGroupRow> Groups, IReadOnlyList<LemmaFormRow> Forms, int SkippedWords, IReadOnlyList<string> SkippedCodes);

public enum GrammarFormsRebuildStatus
{
    Succeeded,
    Failed,

    /// <summary>Another rebuild holds the advisory lock; nothing was written.</summary>
    Busy,
}

public sealed record GrammarFormsRebuildResult(
    GrammarFormsRebuildStatus Status,
    int? RunId = null,
    int Groups = 0,
    int Rows = 0,
    int SkippedWords = 0,
    int DurationMs = 0,
    string? Error = null);
