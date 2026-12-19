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

/// <summary>
/// One distinct surface spelling of the Greek words with its number of words: NT words (SQL group-by over <c>StepGreekWords</c>, always confirmed) or
/// LXX words (<c>LxxWordTags</c> ⨝ <c>LxxWords</c>, 0037.6) with the status of their tag.
/// </summary>
public sealed record GreekWordFormSource(string Strongs, string Lemma, string LemmaNoDiacritics, string Code, string Greek, int Occurrences,
    string Corpus = LemmaFormCorpus.Nt, string Status = LemmaFormStatus.Confirmed);

/// <summary>One distinct spelling of the Hebrew/Aramaic words (SQL group-by over <c>StepHebrewWords</c>): STEP's disambiguated Strong's string with the root in braces (<c>H9001/{H6965B}</c>), the segmented grammar code (<c>Hc/Vqw3ms</c>), the segmented normalised text (<c>וַ/יָּ֣קָם</c>) and the number of words.</summary>
public sealed record HebrewWordFormSource(string DisambiguatedStrongs, string Grammar, string HebrewNormalised, int Occurrences);

/// <summary>Lemma, transliteration and gloss of a disambiguated Hebrew/Aramaic Strong's number (<c>StepStrongsLexicon</c>).</summary>
public sealed record HebrewLexiconEntry(string Strongs, string Lemma, string LemmaNoDiacritics, string Transliteration, string Gloss);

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
public sealed record GrammarFormsBuild(
    IReadOnlyList<LemmaFormGroupRow> Groups,
    IReadOnlyList<LemmaFormRow> Forms,
    int SkippedWords,
    IReadOnlyList<string> SkippedCodes,
    IReadOnlyDictionary<string, int>? SkipReasons = null)
{
    /// <summary>Greek and Hebrew builds side by side, written in one transaction.</summary>
    public static GrammarFormsBuild Merge(params GrammarFormsBuild[] builds) => new(
        [.. builds.SelectMany(b => b.Groups)],
        [.. builds.SelectMany(b => b.Forms)],
        builds.Sum(b => b.SkippedWords),
        [.. builds.SelectMany(b => b.SkippedCodes).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
        builds.SelectMany(b => b.SkipReasons ?? new Dictionary<string, int>()).GroupBy(r => r.Key).ToDictionary(g => g.Key, g => g.Sum(r => r.Value)));
}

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
    string? Error = null,
    IReadOnlyList<AttestedAddition>? AttestedAdditions = null);
