using System.Text.RegularExpressions;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.Models.Vocab;

namespace UnshackledWord.Application.Features.Composition.Agent;

/// <summary>A lexicon row as the input builder needs it: key, language, spelling, gloss and STEP morphology (the lexicon text is loaded per batch).</summary>
public sealed record CompositionLexiconEntry(string Key, int LanguageId, string Word, string? Transliteration, string? Gloss, string? Morphology);

/// <summary>The dictionary text of an entry (<c>StrongsDictionary</c>): the derivation phrase and the short definition.</summary>
public sealed record CompositionDictionaryText(string? Derivation, string? StrongsDef);

/// <summary>What the vocab roots (roadmap 0030) say about an entry: its root key, the keys of its stripped prepositions and the root's parent root key (each may be null or empty).</summary>
public sealed record CompositionVocabHint(string? RootKey, IReadOnlyList<string> PrefixKeys, string? ParentRootKey);

/// <summary>STEP's proper name codes; their etymology is out of scope of the composition run (06-ai-mode.md, "Selection").</summary>
public static partial class CompositionProperName
{
    /// <summary><c>N:N-M-P</c>, <c>N:N-F-P</c>, <c>N:N--PG</c> (persons), <c>N:N--L</c>/<c>LG</c> (places), <c>N:N-M-T</c> (tribes and peoples) and the indeclinable Greek <c>G:N-PRI</c>.</summary>
    public static bool Is(string? morphology) => !string.IsNullOrWhiteSpace(morphology) && NameRegex().IsMatch(morphology.Trim());

    [GeneratedRegex(@"^(?:N:[NA]-[MF]?-[PLT]G?|G:N-PRI)$")]
    private static partial Regex NameRegex();
}

/// <summary>
/// Lookups over the lexicon of one run (every row of the lexicon language, without the lexicon text): by key, by Strong's number (a number can have several
/// STEP rows: <c>G3624G</c>/<c>G3624H</c>) and the Greek prepositions. Built once per run.
/// </summary>
public sealed partial class CompositionLexiconIndex
{
    private readonly Dictionary<string, CompositionLexiconEntry> _byKey;
    private readonly Dictionary<(char Letter, int Number), List<CompositionLexiconEntry>> _byNumber = [];
    private readonly List<(CompositionLexiconEntry Entry, string Plain)> _spelling = [];
    private readonly List<(CompositionLexiconEntry Entry, string Plain)> _prepositions = [];

    public CompositionLexiconIndex(IEnumerable<CompositionLexiconEntry> entries)
    {
        _byKey = entries.GroupBy(e => e.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        foreach (var entry in _byKey.Values.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            if (TryNumber(entry.Key, out var letter, out var number))
            {
                if (!_byNumber.TryGetValue((letter, number), out var rows))
                {
                    _byNumber[(letter, number)] = rows = [];
                }

                rows.Add(entry);
            }

            var plain = VocabText.Normalize(entry.Word);

            if (plain.Length >= CompositionInputBuilder.MinSpellingLength)
            {
                _spelling.Add((entry, plain));
            }

            if (entry.Morphology == "G:PREP" && plain.Length >= 2)
            {
                _prepositions.Add((entry, plain));
            }
        }
    }

    public int Count => _byKey.Count;

    public bool TryGet(string key, out CompositionLexiconEntry entry) => _byKey.TryGetValue(key, out entry!);

    /// <summary>All lexicon rows of a Strong's number (letter <c>G</c>/<c>H</c> and number); empty when the number is not in the lexicon.</summary>
    public IReadOnlyList<CompositionLexiconEntry> ByNumber(char letter, int number) => _byNumber.TryGetValue((letter, number), out var rows) ? rows : [];

    /// <summary>Greek prepositions the (normalised) word starts with, longest first.</summary>
    public IEnumerable<CompositionLexiconEntry> PrepositionsStartingWith(string plainWord, string selfKey) =>
        _prepositions.Where(p => p.Entry.Key != selfKey && plainWord.Length > p.Plain.Length && plainWord.StartsWith(p.Plain, StringComparison.Ordinal))
            .OrderByDescending(p => p.Plain.Length).ThenBy(p => p.Entry.Key, StringComparer.Ordinal).Select(p => p.Entry);

    /// <summary>Entries of the same language whose spelling is part of the word (at least <see cref="CompositionInputBuilder.MinSpellingLength"/> letters), longest first.</summary>
    public IEnumerable<CompositionLexiconEntry> SpellingParts(CompositionLexiconEntry self, string plainWord) =>
        _spelling.Where(s => s.Entry.Key != self.Key && s.Entry.LanguageId == self.LanguageId && s.Plain.Length < plainWord.Length && plainWord.Contains(s.Plain, StringComparison.Ordinal))
            .OrderByDescending(s => s.Plain.Length).ThenBy(s => s.Entry.Key, StringComparer.Ordinal).Select(s => s.Entry);

    public static bool TryNumber(string key, out char letter, out int number)
    {
        var match = KeyRegex().Match(key);
        letter = match.Success ? match.Groups[1].Value[0] : default;
        number = 0;

        return match.Success && int.TryParse(match.Groups[2].Value, out number);
    }

    [GeneratedRegex(@"^([GH])(\d+)[A-Za-z]?$")]
    private static partial Regex KeyRegex();
}

/// <summary>
/// Pure builder of <see cref="CompositionInput"/> (roadmap 0034.9): maps the Strong's numbers of the derivation text to STEP keys (a number with several
/// STEP rows becomes an <see cref="CompositionAmbiguity"/>, never a guess), collects the candidate entries (Strong's numbers of the derivation first, then the
/// vocab roots, Greek prepositions and spelling parts, cut to <see cref="CompositionPackage.MaxCandidates"/> by the package) and the existing confirmed set.
/// Root siblings are filled by <c>CompositionRunRepository</c> (0034.10), not here.
/// </summary>
public static partial class CompositionInputBuilder
{
    public const int MinSpellingLength = 3;
    private const int MaxSpellingCandidates = 4;

    public static CompositionInput Build(
        CompositionLexiconEntry entry,
        string? lexiconText,
        CompositionDictionaryText? dictionary,
        CompositionVocabHint? vocab,
        CompositionExistingSet? existing,
        CompositionLexiconIndex index,
        string? problem = null)
    {
        var candidates = new List<CompositionCandidate>();
        var ambiguities = new List<CompositionAmbiguity>();
        var derivation = MapDerivation(dictionary?.Derivation, entry.Key, index, candidates, ambiguities);

        foreach (var (key, why) in VocabKeys(vocab))
        {
            Add(candidates, index, key, why);
        }

        var plain = VocabText.Normalize(entry.Word);

        if (CompositionLanguage.IsGreek(entry.LanguageId))
        {
            foreach (var preposition in index.PrepositionsStartingWith(plain, entry.Key).Take(2))
            {
                Add(candidates, index, preposition.Key, CompositionCandidateWhy.Preposition);
            }
        }

        foreach (var part in index.SpellingParts(entry, plain).Take(MaxSpellingCandidates))
        {
            Add(candidates, index, part.Key, CompositionCandidateWhy.Spelling);
        }

        var parse = ambiguities.Count > 0 ? new CompositionParseInfo(StrongsCompositionReasons.Ambiguous, dictionary?.Derivation, "A Strong's number of the derivation has several STEP entries.", ambiguities) : null;

        return new CompositionInput(
            entry.Key,
            entry.LanguageId,
            entry.Word,
            entry.Transliteration,
            entry.Gloss,
            entry.Morphology,
            lexiconText,
            derivation,
            dictionary?.StrongsDef,
            parse,
            null,
            candidates,
            existing,
            problem);
    }

    private static IEnumerable<(string Key, string Why)> VocabKeys(CompositionVocabHint? vocab)
    {
        if (vocab is null)
        {
            yield break;
        }

        foreach (var key in vocab.PrefixKeys)
        {
            yield return (key, CompositionCandidateWhy.VocabRoot);
        }

        if (!string.IsNullOrEmpty(vocab.RootKey))
        {
            yield return (vocab.RootKey, CompositionCandidateWhy.VocabRoot);
        }

        if (!string.IsNullOrEmpty(vocab.ParentRootKey))
        {
            yield return (vocab.ParentRootKey, CompositionCandidateWhy.VocabParent);
        }
    }

    private static void Add(List<CompositionCandidate> list, CompositionLexiconIndex index, string key, string why)
    {
        if (index.TryGet(key, out var found) && list.All(c => c.Key != key))
        {
            list.Add(ToCandidate(found, why));
        }
    }

    private static CompositionCandidate ToCandidate(CompositionLexiconEntry e, string why) => new(e.Key, e.Word, e.Gloss, ExtraOf(e.Key), why);

    /// <summary>The STEP letter of a key (<c>G</c> in <c>G3624G</c>), null for a key without one.</summary>
    public static string? ExtraOf(string key) => key.Length > 1 && char.IsLetter(key[^1]) && char.IsDigit(key[^2]) ? key[^1].ToString() : null;

    /// <summary>
    /// Rewrites the Strong's numbers of the derivation phrase to STEP keys where the number has exactly one STEP row of its language (the phrase says
    /// <c>G1909</c>, the key is <c>G1909</c>; the padding differs for old files), adds those entries to <paramref name="candidates"/> and lists the numbers with
    /// several rows as ambiguities. A number the lexicon does not know is left as written.
    /// </summary>
    private static string? MapDerivation(string? derivation, string selfKey, CompositionLexiconIndex index, List<CompositionCandidate> candidates, List<CompositionAmbiguity> ambiguities)
    {
        if (string.IsNullOrWhiteSpace(derivation))
        {
            return null;
        }

        var seenAmbiguous = new HashSet<string>(StringComparer.Ordinal);

        return RefRegex().Replace(derivation, match =>
        {
            var letter = match.Groups[1].Value[0];
            var number = int.Parse(match.Groups[2].Value);
            var rows = index.ByNumber(letter, number);

            switch (rows.Count)
            {
                case 0:
                    return match.Value;
                case 1:
                    if (rows[0].Key != selfKey)
                    {
                        Add(candidates, index, rows[0].Key, CompositionCandidateWhy.StrongsNumber);
                    }

                    return rows[0].Key;
                default:
                    var reference = $"{letter}{number:D4}";

                    if (seenAmbiguous.Add(reference))
                    {
                        ambiguities.Add(new CompositionAmbiguity(reference, rows.Where(r => r.Key != selfKey).Select(r => ToCandidate(r, CompositionCandidateWhy.StrongsNumber)).ToList()));
                    }

                    return match.Value;
            }
        });
    }

    /// <summary>The confirmed set of an entry as the package sends it with "Geprüfte erneut prüfen"; null without a confirmed check row.</summary>
    public static CompositionExistingSet? ExistingOf(StrongsCompositionCheckDbo? confirmed, IEnumerable<StrongsCompositionLinkDbo> confirmedLinks) =>
        confirmed is null
            ? null
            : new CompositionExistingSet(
                confirmed.Source,
                confirmed.Outcome,
                confirmedLinks.OrderBy(l => l.Position).Select(l => new CompositionExistingPart(l.ComponentKey, l.ComponentForm, l.Kind)).ToList());

    [GeneratedRegex(@"\b([GH])0*(\d+)\b")]
    private static partial Regex RefRegex();
}

/// <summary>The skip reasons of the text parse (<c>StrongsCompositionBuilder.Reason*</c>), repeated here because Application cannot reference the seeding project.</summary>
public static class StrongsCompositionReasons
{
    public const string Ambiguous = "ambiguous";
}
