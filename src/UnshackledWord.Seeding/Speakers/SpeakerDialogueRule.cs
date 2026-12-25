using System.Text.RegularExpressions;

namespace UnshackledWord.Seeding.Speakers;

/// <summary>One speech: the verses (English counting) its words stand in and what its span says.</summary>
public sealed record SpeakerSpeech(IReadOnlyList<SpeakerVerse> Verses, SpeakerMark Mark);

public enum SpeakerSpeechOutcome
{
    Kept,
    Corrected,
    Opened,
}

/// <summary>Who speaks one speech; null speaker = open, the alternatives are then the candidates.</summary>
public sealed record SpeakerDecision(int? SpeakerId, IReadOnlyList<int> AltSpeakerIds, SpeakerSpeechOutcome Outcome);

/// <summary>
/// The repair of the source (roadmap 0041.3b, 03-import-and-model.md "Repair of the source"), pure. Principle: no colour is better than a wrong colour.
/// <list type="bullet">
/// <item>Casting hint: where a span names the "Default Character" of a Glyssen line, the "Character ID" of that line replaces it.</item>
/// <item>Dialogue verses (two or more certain speakers in Glyssen): the speaker column is not used. Only one candidate common to all verses of the speech,
/// else the referent label decides when it names exactly one candidate (or several together with the one of the span: they speak jointly).</item>
/// <item>Doubtful verses: where Glyssen notes "Needs Review" and the referent means none of the speakers of the span, the speech is opened.</item>
/// <item>Elimination: a speech without referent keeps the speaker of its span when the only other speech of the verse is the other one of two candidates.</item>
/// <item>Consistency: when all speeches of a dialogue verse would get the same speaker, those taken from the referent are opened. Beside a speech of
/// the verse that stays open, a referent is only taken when the span names the same speaker.</item>
/// </list>
/// </summary>
public sealed partial class SpeakerDialogueRule
{
    private enum Basis
    {
        Span,
        SoleCandidate,
        Referent,
        Joint,
        Elimination,
        Open,
    }

    private sealed record Choice(Basis Basis, int? SpeakerId, IReadOnlyList<int> AltSpeakerIds, int SourceSpeakerId);

    private static readonly HashSet<string> Articles = new(["the", "a", "an", "jewish", "christ", "other", "some", "of"], StringComparer.Ordinal);

    /// <summary>Where the description of a name begins: "man born blind whom Jesus healed", "angel of the LORD".</summary>
    private static readonly HashSet<string> Qualifiers = new(["who", "whom", "of", "from", "in", "to", "with", "at", "before", "under", "during", "which", "that", "on", "for", "by"],
        StringComparer.Ordinal);

    /// <summary>Too general to match a longer name: "king" is not every king.</summary>
    private static readonly HashSet<string> General = new(["man", "woman", "people", "servant", "king", "priest", "son"], StringComparer.Ordinal);

    private static readonly HashSet<string> EndingInS = new(["jesus", "moses", "judas", "thomas", "cleopas", "phinehas"], StringComparer.Ordinal);

    private readonly IReadOnlyDictionary<string, int> _speakerIds;
    private readonly Dictionary<SpeakerVerse, List<GlyssenLine>> _lines;
    private readonly Dictionary<SpeakerVerse, List<int>> _candidates = [];
    private readonly Dictionary<int, List<HashSet<string>>> _names;

    public SpeakerDialogueRule(IReadOnlyList<GlyssenLine> glyssen, IReadOnlyDictionary<string, int> speakerIds)
    {
        _speakerIds = speakerIds;
        _lines = glyssen.GroupBy(l => l.Verse).ToDictionary(g => g.Key, g => g.ToList());
        _names = speakerIds.GroupBy(p => p.Value, p => Head(p.Key)).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var (verse, lines) in _lines)
        {
            var certain = lines.Where(l => l.QuoteType != "Alternate" && !SpeakerAssigner.IgnoredQuoteTypes.Contains(l.QuoteType))
                .SelectMany(l => Ids(SpeakerSourceReader.SplitNames(l.Character)))
                .Distinct()
                .ToList();
            if (certain.Count > 0)
            {
                _candidates[verse] = certain;
            }
        }
    }

    /// <summary>The speaker called "Jesus", if the list has one.</summary>
    public int? JesusId => _speakerIds.TryGetValue("Jesus", out var id) ? id : null;

    /// <summary>The decisions for the speeches of one book, in the order given.</summary>
    public List<SpeakerDecision> Decide(IReadOnlyList<SpeakerSpeech> speeches)
    {
        var choices = speeches.Select(Choose).ToList();

        // the referent alone is not reliable (1 Samuel 17:37 names David for both speeches): two candidates, several speeches, one speaker is a contradiction
        var opened = new Dictionary<int, IReadOnlyList<int>>();
        var byVerse = speeches.SelectMany((s, i) => s.Verses.Select(v => (Verse: v, Index: i))).GroupBy(p => p.Verse, p => p.Index);
        foreach (var verse in byVerse)
        {
            var indexes = verse.ToList();
            if (indexes.Count < 2 || !_candidates.TryGetValue(verse.Key, out var candidates) || candidates.Count < 2)
            {
                continue;
            }

            var named = indexes.Select(i => choices[i].Basis is Basis.Referent or Basis.SoleCandidate ? choices[i].SpeakerId : null).Distinct().ToList();
            var sameSpeaker = named is [{ }];
            var unresolved = indexes.Any(i => choices[i].Basis == Basis.Open);
            foreach (var i in indexes.Where(i => choices[i].Basis == Basis.Referent))
            {
                // beside an unresolved speech nothing can be checked, so the referent needs the span to agree with it
                if (sameSpeaker || (unresolved && choices[i].SpeakerId != choices[i].SourceSpeakerId))
                {
                    opened[i] = CandidatesOf(speeches[i]);
                }
            }
        }

        // "They said to him: Caesar's. Then he said to them: …": no referent, two candidates, the other one is the next speech's: the span agrees by elimination
        foreach (var verse in byVerse)
        {
            var indexes = verse.ToList();
            if (indexes.Count != 2 || !_candidates.TryGetValue(verse.Key, out var candidates) || candidates.Count != 2)
            {
                continue;
            }

            foreach (var (open, other) in new[] { (indexes[0], indexes[1]), (indexes[1], indexes[0]) })
            {
                var choice = choices[open];
                if (choice.Basis == Basis.Open && speeches[open].Verses.Count == 1 && !HasReferent(speeches[open])
                    && choices[other] is { Basis: Basis.Referent, SpeakerId: { } named } && !opened.ContainsKey(other)
                    && candidates.Contains(choice.SourceSpeakerId) && named != choice.SourceSpeakerId)
                {
                    choices[open] = new Choice(Basis.Elimination, choice.SourceSpeakerId, [], choice.SourceSpeakerId);
                }
            }
        }

        return choices.Select((c, i) =>
        {
            if (opened.TryGetValue(i, out var candidates))
            {
                return new SpeakerDecision(null, candidates.Order().ToArray(), SpeakerSpeechOutcome.Opened);
            }

            var outcome = c.SpeakerId is null ? SpeakerSpeechOutcome.Opened
                : c.SpeakerId == c.SourceSpeakerId ? SpeakerSpeechOutcome.Kept
                : SpeakerSpeechOutcome.Corrected;
            return new SpeakerDecision(c.SpeakerId, c.AltSpeakerIds, outcome);
        }).ToList();
    }

    private Choice Choose(SpeakerSpeech speech)
    {
        var source = speech.Mark.SpeakerId;
        var span = Character(speech);
        var perVerse = speech.Verses.Where(_candidates.ContainsKey).Select(v => _candidates[v]).ToList();
        var parts = LabelParts(speech.Mark.Span?.ReferentLabel ?? string.Empty);
        if (perVerse.All(c => c.Count < 2))
        {
            // Glyssen itself doubts the verse and the referent means none of the speakers of the span (Genesis 18:5: "men", the span says Abraham)
            int[] spanSpeakers = [span.SpeakerId, .. span.AltSpeakerIds];
            return parts.Count > 0 && NeedsReview(speech) && Named(parts, spanSpeakers).Count == 0
                ? new Choice(Basis.Open, null, spanSpeakers.Concat(Listed(speech)).Distinct().Order().ToArray(), source)
                : new Choice(Basis.Span, span.SpeakerId, span.AltSpeakerIds, source);
        }

        // one candidate speaks in every verse of the speech: a long speech is not opened because one of its verses has a second speaker
        var common = perVerse.Skip(1).Aggregate(perVerse[0].AsEnumerable(), (all, next) => all.Intersect(next)).ToList();
        if (common.Count == 1)
        {
            return new Choice(Basis.SoleCandidate, common[0], [], source);
        }

        var candidates = CandidatesOf(speech);
        var named = Named(parts, candidates);
        if (named.Count == 1)
        {
            return new Choice(Basis.Referent, named[0], [], source);
        }

        if (parts.Count > 1 && named.Count > 1 && named.Contains(span.SpeakerId))
        {
            return new Choice(Basis.Joint, span.SpeakerId, named.Where(id => id != span.SpeakerId).Order().ToArray(), source);
        }

        return new Choice(Basis.Open, null, candidates.Order().ToArray(), source);
    }

    private static bool HasReferent(SpeakerSpeech speech) => LabelParts(speech.Mark.Span?.ReferentLabel ?? string.Empty).Count > 0;

    private bool NeedsReview(SpeakerSpeech speech) =>
        speech.Verses.Any(v => _lines.TryGetValue(v, out var lines) && lines.Any(l => l.Character == "Needs Review"));

    /// <summary>Every speaker Glyssen lists for the verses of the speech, the doubtful ones included.</summary>
    private IEnumerable<int> Listed(SpeakerSpeech speech) =>
        speech.Verses.SelectMany(v => _lines.TryGetValue(v, out var lines) ? lines : []).SelectMany(l => Ids(SpeakerSourceReader.SplitNames(l.Character)));

    /// <summary>The candidates of all verses of the speech that can be meant: the common ones, else all.</summary>
    private List<int> CandidatesOf(SpeakerSpeech speech)
    {
        var perVerse = speech.Verses.Where(_candidates.ContainsKey).Select(v => _candidates[v]).ToList();
        var all = perVerse.SelectMany(c => c).Distinct().ToList();
        var common = all.Where(id => perVerse.All(c => c.Contains(id))).ToList();
        return common.Count > 0 ? common : all;
    }

    /// <summary>The speaker of the span with the casting hints replaced: the "Default Character" is for audio recordings, the "Character ID" speaks.</summary>
    private SpeakerMark Character(SpeakerSpeech speech)
    {
        if (speech.Mark.Span is not { } span)
        {
            return speech.Mark;
        }

        var ids = Ids(SpeakerSourceReader.SplitNames(span.Speaker).Concat(SpeakerSourceReader.SplitNames(span.AltSpeaker))
                .SelectMany(name => CharacterOf(name, speech.Verses)))
            .Distinct()
            .ToList();
        return ids.Count == 0 ? speech.Mark : new SpeakerMark(ids[0], ids.Skip(1).Order().ToArray(), span);
    }

    private IEnumerable<string> CharacterOf(string name, IReadOnlyList<SpeakerVerse> verses)
    {
        foreach (var verse in verses)
        {
            var lines = _lines.GetValueOrDefault(verse) ?? [];
            if (lines.Any(l => l.Character == name))
            {
                return [name];
            }

            if (lines.FirstOrDefault(l => l.DefaultCharacter == name) is { } line)
            {
                return SpeakerSourceReader.SplitNames(line.Character);
            }
        }

        return [name];
    }

    private IEnumerable<int> Ids(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            if (name != "Needs Review" && !name.StartsWith("narrator-", StringComparison.Ordinal) && _speakerIds.TryGetValue(name, out var id))
            {
                yield return id;
            }
        }
    }

    /// <summary>The candidates the referent label means, compared by the words of their source names.</summary>
    private List<int> Named(IReadOnlyList<HashSet<string>> parts, IReadOnlyList<int> candidates)
    {
        if (parts.Count == 0)
        {
            return [];
        }

        var exact = candidates.Where(id => _names[id].Any(name => parts.Any(name.SetEquals))).ToList();
        if (parts.Count == 1 && exact.Count == 1)
        {
            return exact;
        }

        return candidates.Where(id => _names[id].Any(name => parts.Any(part => Matches(part, name)))).ToList();
    }

    private static bool Matches(HashSet<string> part, HashSet<string> name)
    {
        if (name.Count == 0)
        {
            return false;
        }

        if (part.SetEquals(name))
        {
            return true;
        }

        var (shorter, longer) = part.Count <= name.Count ? (part, name) : (name, part);
        return shorter.IsSubsetOf(longer) && !shorter.IsSubsetOf(General);
    }

    private static List<HashSet<string>> LabelParts(string label) =>
        Parentheses().Replace(label, string.Empty).Split(',').Select(Head).Where(h => h.Count > 0).ToList();

    /// <summary>The words that say who is meant: without brackets, appositions, articles, possessives, plural endings and the description behind.</summary>
    private static HashSet<string> Head(string name)
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in Parentheses().Replace(name, string.Empty).Split(',')[0].ToLowerInvariant().Split([' ', '.'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (Qualifiers.Contains(raw) && words.Count > 0)
            {
                break;
            }

            if (Articles.Contains(raw) || raw.EndsWith('\'') || raw.EndsWith('’') || raw.EndsWith("'s", StringComparison.Ordinal)
                || raw.EndsWith("’s", StringComparison.Ordinal))
            {
                continue;
            }

            var word = Singular(raw);
            words.Add(word is "yahweh" or "lord" ? "god" : word);
        }

        return words;
    }

    private static string Singular(string word) => word switch
    {
        "men" => "man",
        "women" => "woman",
        _ when word.EndsWith("ves", StringComparison.Ordinal) => word[..^3] + "fe",
        _ when word.Length > 3 && word.EndsWith('s') && !word.EndsWith("ss", StringComparison.Ordinal) && !EndingInS.Contains(word) => word[..^1],
        _ => word,
    };

    [GeneratedRegex(@"\([^)]*\)?")]
    private static partial Regex Parentheses();
}
