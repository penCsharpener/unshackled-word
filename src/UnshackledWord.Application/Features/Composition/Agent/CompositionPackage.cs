using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using UnshackledWord.Application.Features.AgentMapping;

namespace UnshackledWord.Application.Features.Composition.Agent;

/// <summary>Lexicon language ids (<c>StepStrongsLexicon."LanguageId"</c>): the value of <c>AgentRuns.BibleBookId</c> in mode <c>composition</c>.</summary>
public static class CompositionLanguage
{
    public const int Hebrew = 0;
    public const int Aramaic = 1;
    public const int Greek = 2;

    public static bool IsGreek(int languageId) => languageId == Greek;

    /// <summary>The prompt language of a lexicon language: Hebrew and Aramaic share <c>composition-hebrew</c>.</summary>
    public static string PromptLanguage(int languageId) => AgentPromptProvider.CompositionPrefix + (IsGreek(languageId) ? "greek" : "hebrew");
}

/// <summary>
/// A lexicon entry the model may name as a component. <see cref="Why"/> says where it came from (<see cref="CompositionCandidateWhy"/>); <see cref="Extra"/>
/// is the STEP letter of the key (<c>G</c> in <c>G3624G</c>), which is what tells two rows of one Strong's number apart.
/// </summary>
public sealed record CompositionCandidate(string Key, string Word, string? Gloss = null, string? Extra = null, string? Why = null);

/// <summary>Why an entry is a candidate (the <c>why</c> column of the package).</summary>
public static class CompositionCandidateWhy
{
    public const string StrongsNumber = "strongs-number";
    public const string Spelling = "spelling";
    public const string Preposition = "preposition";
    public const string VocabRoot = "vocab-root";
    public const string VocabParent = "vocab-parent";
}

/// <summary>A Strong's number of the derivation text that has several STEP rows (<c>G3624</c> = <c>G3624G</c> and <c>G3624H</c>): the model picks one of the candidates or none.</summary>
public sealed record CompositionAmbiguity(string Reference, IReadOnlyList<CompositionCandidate> Candidates);

/// <summary>What the deterministic text parse (0034.6) found: why it wrote nothing (<c>ambiguous</c>, <c>unparsed</c>, <c>partial</c>, <c>open</c>, <c>unmapped</c>) and the phrase it saw.</summary>
public sealed record CompositionParseInfo(string Reason, string? Phrase = null, string? Detail = null, IReadOnlyList<CompositionAmbiguity>? Ambiguities = null);

/// <summary>A word of the same vocab root family with its known composition as text (<c>σύν + μαρτυρέω</c>), to keep answers consistent within a family.</summary>
public sealed record CompositionSibling(string Key, string Word, string? Gloss = null, string? Composition = null);

/// <summary>One part of an existing (confirmed) set. A form-only part has no key.</summary>
public sealed record CompositionExistingPart(string? ComponentKey, string? ComponentForm, string Kind);

/// <summary>A confirmed set the entry already has (text-parse, vocab, ai or human): sent only with the run option "Geprüfte erneut prüfen", and the reference for contradictions.</summary>
public sealed record CompositionExistingSet(string Source, string Outcome, IReadOnlyList<CompositionExistingPart> Parts);

/// <summary>
/// One lexicon entry of a batch (everything the pure package needs; the executor of 0034.9 loads it). <see cref="Lexicon"/> is the raw STEP lexicon text
/// (cleaned and cut by <see cref="CompositionPackage.CleanLexicon"/>), <see cref="Derivation"/> and <see cref="StrongsDef"/> come from
/// <c>StrongsDictionary</c>. <see cref="Problem"/> is the reason an earlier answer was rejected, for the second call.
/// </summary>
public sealed record CompositionInput(
    string Key,
    int LanguageId,
    string Word,
    string? Transliteration = null,
    string? Gloss = null,
    string? Morphology = null,
    string? Lexicon = null,
    string? Derivation = null,
    string? StrongsDef = null,
    CompositionParseInfo? Parse = null,
    IReadOnlyList<CompositionSibling>? Siblings = null,
    IReadOnlyList<CompositionCandidate>? Candidates = null,
    CompositionExistingSet? Existing = null,
    string? Problem = null)
{
    /// <summary>
    /// Every key the model may use for this entry: the ambiguity candidates and the candidate list as the package sends them (the cut of
    /// <see cref="CompositionPackage.MaxCandidates"/> applied), without the entry itself.
    /// </summary>
    public IReadOnlySet<string> AllowedKeys => CompositionPackage.AllowedKeysOf(this);
}

/// <summary>
/// The package and answer of run mode <c>composition</c> (roadmap 0034.8, docs/roadmaps/0034-word-composition/06-ai-mode.md). Package:
/// <c>{"lang":"greek","entries":[{"key":"G0094","word":"ἀδικία",...,"derivation":"from G0094 ...","ambiguous":[{"ref":"G3624","candidates":[...]}],
/// "siblings":[...],"candidates":[{"key":"G1342","word":"δίκαιος","why":"strongs-number"}]}]}</c>, empty fields are left out. The entry key is the id.
/// Answer: <see cref="CompositionAnswerParser"/>.
/// </summary>
public static partial class CompositionPackage
{
    public const int MaxLexiconLength = 600;
    public const int MaxCandidates = 12;
    public const int MaxSiblings = 8;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>The lexicon text as plain text on one line, HTML tags stripped, cut to <see cref="MaxLexiconLength"/> characters; null when empty.</summary>
    public static string? CleanLexicon(string? lexicon)
    {
        if (string.IsNullOrWhiteSpace(lexicon))
        {
            return null;
        }

        var text = WhitespaceRegex().Replace(TagRegex().Replace(lexicon, " "), " ").Trim();

        return text.Length == 0 ? null : text.Length > MaxLexiconLength ? text[..MaxLexiconLength] : text;
    }

    /// <summary>
    /// The candidate list of an entry: the ambiguity candidates are listed with their number (<c>ambiguous</c>), the rest here: duplicates and the entry
    /// itself dropped, in the given order (the caller puts the most telling first), cut to <see cref="MaxCandidates"/>.
    /// </summary>
    public static IReadOnlyList<CompositionCandidate> CandidatesOf(CompositionInput entry)
    {
        var ambiguous = AmbiguityKeys(entry);
        var seen = new HashSet<string>(StringComparer.Ordinal) { entry.Key };
        var list = new List<CompositionCandidate>();

        foreach (var candidate in entry.Candidates ?? [])
        {
            if (list.Count < MaxCandidates && !ambiguous.Contains(candidate.Key) && seen.Add(candidate.Key))
            {
                list.Add(candidate);
            }
        }

        return list;
    }

    internal static IReadOnlySet<string> AllowedKeysOf(CompositionInput entry)
    {
        var keys = new HashSet<string>(AmbiguityKeys(entry), StringComparer.Ordinal);
        keys.UnionWith(CandidatesOf(entry).Select(c => c.Key));
        keys.Remove(entry.Key);

        return keys;
    }

    private static HashSet<string> AmbiguityKeys(CompositionInput entry) =>
        entry.Parse?.Ambiguities?.SelectMany(a => a.Candidates).Select(c => c.Key).ToHashSet(StringComparer.Ordinal) ?? [];

    public static string Build(int languageId, IReadOnlyList<CompositionInput> entries)
    {
        var rows = entries.Select(e => new
        {
            key = e.Key,
            word = e.Word,
            translit = Empty(e.Transliteration),
            gloss = Empty(e.Gloss),
            pos = Empty(e.Morphology),
            lexicon = CleanLexicon(e.Lexicon),
            derivation = Empty(e.Derivation),
            def = Empty(e.StrongsDef),
            parse = e.Parse is null
                ? null
                : new { reason = e.Parse.Reason, phrase = Empty(e.Parse.Phrase), detail = Empty(e.Parse.Detail) },
            ambiguous = e.Parse?.Ambiguities is { Count: > 0 } ambiguities
                ? ambiguities.Select(a => new { @ref = a.Reference, candidates = a.Candidates.Select(Row).ToList() }).ToList()
                : null,
            siblings = e.Siblings is { Count: > 0 } siblings
                ? siblings.Where(s => s.Key != e.Key).Take(MaxSiblings).Select(s => new { key = s.Key, word = s.Word, gloss = Empty(s.Gloss), composition = Empty(s.Composition) }).ToList()
                : null,
            candidates = CandidatesOf(e) is { Count: > 0 } candidates ? candidates.Select(Row).ToList() : null,
            existing = e.Existing is null
                ? null
                : new
                {
                    source = e.Existing.Source,
                    outcome = e.Existing.Outcome,
                    parts = e.Existing.Parts.Select(p => new { kind = p.Kind, key = p.ComponentKey, form = p.ComponentForm }).ToList(),
                },
            problem = Empty(e.Problem),
        });

        return JsonSerializer.Serialize(new { lang = CompositionLanguage.IsGreek(languageId) ? "greek" : "hebrew", entries = rows }, Json);
    }

    private static object Row(CompositionCandidate c) => new { key = c.Key, word = c.Word, gloss = Empty(c.Gloss), extra = Empty(c.Extra), why = Empty(c.Why) };

    private static string? Empty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}

/// <summary>The prompt messages of run mode <c>composition</c>: the static system prefix is the prompt file (<c>composition-greek-v1.md</c> …), the user message wraps the package.</summary>
public static class CompositionPrompt
{
    public const string UserIntro =
        "Decide the composition of every entry of this package. Use only the candidate keys given for each entry; answer unknown when you are not sure. "
        + "Reply with the JSON object of the schema and nothing else.";

    public static string UserMessage(string packageJson) => UserIntro + "\n\n" + packageJson;
}
