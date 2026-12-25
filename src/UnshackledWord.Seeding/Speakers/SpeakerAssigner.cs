using System.Text.RegularExpressions;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Seeding.Macula;

namespace UnshackledWord.Seeding.Speakers;

/// <summary>
/// One speech: the speaker a span names (<see cref="SpeakerId"/> and <see cref="AltSpeakerIds"/> as its columns say) and the span itself, which
/// <see cref="SpeakerDialogueRule"/> reads again after the alignment. Every span gets its own instance.
/// </summary>
public sealed record SpeakerMark(int SpeakerId, IReadOnlyList<int> AltSpeakerIds, SpeakerSpan? Span = null);

/// <summary>One word of the source (Hebrew: its morphemes joined): the speaker of its span, if any, and whether it is quoted.</summary>
public sealed record SpeakerWord(SpeakerVerse Verse, string Text, int Depth, SpeakerMark? Mark);

/// <summary>
/// Counts of one book: source words and how many found a STEP word; STEP words by origin of their speaker; speeches (spans) by what the repair rules did
/// with the speaker of the span.
/// </summary>
public sealed record SpeakerBookReport(int BibleBookId, int SourceWords, int Aligned, int WithSpeaker, int Filled, int Open)
{
    public int SpansKept { get; init; }

    public int SpansCorrected { get; init; }

    public int SpansOpened { get; init; }

    public double Rate => SourceWords == 0 ? 0 : 100.0 * Aligned / SourceWords;
}

/// <summary>
/// The rules of roadmap 0041.3 (03-import-and-model.md), pure: speakers of the spans on the source words, alignment with the STEP words
/// (<see cref="MaculaStepAligner"/>), the repair of the source (<see cref="SpeakerDialogueRule"/>), neighbours for STEP words without counterpart,
/// gap filling from Glyssen.
/// </summary>
public static partial class SpeakerAssigner
{
    internal static readonly HashSet<string> IgnoredQuoteTypes = new(["Potential", "Rare", "Indirect", "Hypothetical", "Quotation"], StringComparer.Ordinal);

    [GeneratedRegex(@"(\s+[ספ׆])+\s*$")]
    private static partial Regex SectionMarks();

    /// <summary>STEP appends the Hebrew section marks (a lone samek, pe or nun) to the last word of a paragraph; their letters would spoil the comparison.</summary>
    public static string WithoutSectionMarks(string stepText) => SectionMarks().Replace(stepText, string.Empty);

    /// <summary>
    /// Puts the speakers of the spans on the words and joins morphemes, per book in text order. The first span that covers a word keeps it
    /// ("the outermost speaker counts"). Names without speaker are reported in <paramref name="errors"/>.
    /// </summary>
    public static Dictionary<int, List<SpeakerWord>> BuildWords(IReadOnlyList<SpeakerListWord> words, IReadOnlyList<SpeakerSpanRange> ranges,
        IReadOnlyDictionary<string, int> speakerIds, ISet<string> errors)
    {
        var marks = new SpeakerMark?[words.Count];
        foreach (var range in ranges.OrderBy(r => r.Start).ThenByDescending(r => r.End))
        {
            var mark = ToMark(range.Span, speakerIds, errors);
            for (var i = range.Start; i <= range.End; i++)
            {
                marks[i] ??= mark;
            }
        }

        var books = new Dictionary<int, List<SpeakerWord>>();
        var start = 0;
        while (start < words.Count)
        {
            var first = words[start];
            var end = start + 1;
            while (end < words.Count && words[end].Verse == first.Verse && words[end].WordNo == first.WordNo)
            {
                end++;
            }

            var text = new System.Text.StringBuilder();
            var depth = 0;
            SpeakerMark? mark = null;
            for (var i = start; i < end; i++)
            {
                text.Append(words[i].Text);
                depth = Math.Max(depth, words[i].Depth);
                mark ??= marks[i];
            }

            if (!books.TryGetValue(first.Verse.BibleBookId, out var list))
            {
                books[first.Verse.BibleBookId] = list = [];
            }

            list.Add(new SpeakerWord(first.Verse, text.ToString(), depth, mark));
            start = end;
        }

        return books;
    }

    private static SpeakerMark? ToMark(SpeakerSpan span, IReadOnlyDictionary<string, int> speakerIds, ISet<string> errors)
    {
        var ids = new List<int>();
        foreach (var name in SpeakerSourceReader.SplitNames(span.Speaker).Concat(SpeakerSourceReader.SplitNames(span.AltSpeaker)))
        {
            // the narrator who quotes is no speaker of the list: the words stay quoted and open, Glyssen may still name who is quoted
            if (name.StartsWith("narrator-", StringComparison.Ordinal))
            {
                continue;
            }

            if (!speakerIds.TryGetValue(name, out var id))
            {
                errors.Add($"Unknown speaker name '{name}' (speaker spans).");
            }
            else if (!ids.Contains(id))
            {
                ids.Add(id);
            }
        }

        return ids.Count == 0 ? null : new SpeakerMark(ids[0], ids.Skip(1).Order().ToArray(), span);
    }

    /// <summary>
    /// The only speaker Glyssen names per verse. Ignored: the unsure quote types, <c>narrator-*</c> and <c>Needs Review</c>. A verse with an unknown name is not
    /// filled: nobody can say that the known one is the only speaker.
    /// </summary>
    public static Dictionary<SpeakerVerse, int> SingleSpeakers(IReadOnlyList<GlyssenLine> lines, IReadOnlyDictionary<string, int> speakerIds, ISet<string> errors)
    {
        var verses = new Dictionary<SpeakerVerse, HashSet<int?>>();
        foreach (var line in lines)
        {
            if (IgnoredQuoteTypes.Contains(line.QuoteType))
            {
                continue;
            }

            foreach (var name in SpeakerSourceReader.SplitNames(line.Character))
            {
                if (name == "Needs Review" || name.StartsWith("narrator-", StringComparison.Ordinal))
                {
                    continue;
                }

                int? id = speakerIds.TryGetValue(name, out var found) ? found : null;
                if (id is null)
                {
                    errors.Add($"Unknown speaker name '{name}' (Glyssen).");
                }

                if (!verses.TryGetValue(line.Verse, out var set))
                {
                    verses[line.Verse] = set = [];
                }

                set.Add(id);
            }
        }

        return verses.Where(v => v.Value.Count == 1 && v.Value.First() is not null).ToDictionary(v => v.Key, v => v.Value.First()!.Value);
    }

    /// <summary>
    /// One book: the rows of <c>SpeakerSourceWords</c> and the counts. Source words and STEP words are compared verse by verse in the counting of the original;
    /// Glyssen is looked up by the STEP reference (English counting).
    /// </summary>
    public static (List<SpeakerSourceRow> Rows, SpeakerBookReport Report) AssignBook(int bookId, IReadOnlyList<SpeakerWord> words,
        IReadOnlyList<SpeakerStepWord> stepWords, IReadOnlyDictionary<SpeakerVerse, int> singleSpeakers, SpeakerDialogueRule dialogue)
    {
        var hebrew = bookId < 40;
        var indexById = new Dictionary<int, int>(stepWords.Count);
        for (var i = 0; i < stepWords.Count; i++)
        {
            indexById[stepWords[i].Id] = i;
        }

        var sources = new SpeakerWord?[stepWords.Count];
        var stepByVerse = stepWords.GroupBy(w => (w.Chapter, w.Verse))
            .ToDictionary(g => g.Key, g => g.Select(w => new Application.Features.Macula.StepAlignWord(w.Id, w.Chapter, w.Verse, WithoutSectionMarks(w.Text))).ToList());
        var aligned = 0;
        foreach (var verse in words.GroupBy(w => (w.Verse.Chapter, w.Verse.Verse)))
        {
            var list = verse.ToList();
            var candidates = stepByVerse.TryGetValue(verse.Key, out var found) ? found : [];
            var alignment = MaculaStepAligner.AlignVerse(list.Select(w => new MaculaWord([], w.Text)).ToList(), candidates, hebrew);
            for (var i = 0; i < list.Count; i++)
            {
                if (alignment.StepWordIds[i] is { } id)
                {
                    aligned++;
                    sources[indexById[id]] = list[i];
                }
            }
        }

        var values = sources.Select((s, i) => s is null ? null : ValueOf(stepWords[i], s)).ToArray();

        // the repair works on whole speeches: the STEP words of one span, with their verses in the English counting that Glyssen uses
        var speeches = sources.Select((s, i) => (s?.Mark, Index: i))
            .Where(w => w.Mark?.Span is not null)
            .GroupBy(w => w.Mark!, w => w.Index, ReferenceEqualityComparer.Instance)
            .Select(g => (Mark: (SpeakerMark)g.Key!, Words: g.ToList()))
            .ToList();
        var decisions = dialogue.Decide(speeches.Select(s => new SpeakerSpeech(
            s.Words.Select(i => VerseOf(bookId, stepWords[i].LxxRefId)).Distinct().ToList(), s.Mark)).ToList());
        for (var s = 0; s < speeches.Count; s++)
        {
            var decision = decisions[s];
            foreach (var i in speeches[s].Words)
            {
                values[i] = values[i]! with
                {
                    SpeakerId = decision.SpeakerId,
                    AltSpeakerIds = decision.AltSpeakerIds,
                    Origin = decision.SpeakerId is null ? SpeakerOrigins.Open : SpeakerOrigins.Span,
                };
            }
        }

        // a STEP word without counterpart takes the speaker of the aligned words around it when both have the same one
        var previous = -1;
        for (var i = 0; i < stepWords.Count; i++)
        {
            if (sources[i] is null)
            {
                continue;
            }

            if (previous >= 0 && values[previous] is { } before && values[i] is { } after && before.SpeakerId == after.SpeakerId && before.Origin == after.Origin)
            {
                for (var gap = previous + 1; gap < i; gap++)
                {
                    values[gap] = before with { LxxRefId = stepWords[gap].LxxRefId, Position = stepWords[gap].Position, Occurrence = stepWords[gap].Occurrence };
                }
            }

            previous = i;
        }

        var jesus = hebrew ? dialogue.JesusId : null;
        var rows = new List<SpeakerSourceRow>();
        foreach (var value in values)
        {
            if (value is null)
            {
                continue;
            }

            // an opened speech carries its candidates and stays open: one of them speaking alone in a verse does not say that it is theirs
            var row = value is { Origin: SpeakerOrigins.Open, AltSpeakerIds.Count: 0 } && singleSpeakers.TryGetValue(VerseOf(bookId, value.LxxRefId), out var speaker)
                ? value with { SpeakerId = speaker, Origin = SpeakerOrigins.Verse }
                : value;
            rows.Add(jesus is { } id ? Without(row, id) : row);
        }

        var report = new SpeakerBookReport(bookId, words.Count, aligned,
            rows.Count(r => r.Origin == SpeakerOrigins.Span),
            rows.Count(r => r.Origin == SpeakerOrigins.Verse),
            rows.Count(r => r.Origin == SpeakerOrigins.Open))
        {
            SpansKept = decisions.Count(d => d.Outcome == SpeakerSpeechOutcome.Kept),
            SpansCorrected = decisions.Count(d => d.Outcome == SpeakerSpeechOutcome.Corrected),
            SpansOpened = decisions.Count(d => d.Outcome == SpeakerSpeechOutcome.Opened),
        };
        return (rows, report);
    }

    /// <summary>Jesus is never a speaker of the Old Testament, whatever Glyssen casts; the words stay open where nobody else is named.</summary>
    private static SpeakerSourceRow Without(SpeakerSourceRow row, int speakerId) =>
        row.SpeakerId != speakerId && !row.AltSpeakerIds.Contains(speakerId)
            ? row
            : row with
            {
                SpeakerId = row.SpeakerId == speakerId ? null : row.SpeakerId,
                AltSpeakerIds = row.AltSpeakerIds.Where(id => id != speakerId).ToArray(),
                Origin = row.SpeakerId == speakerId ? SpeakerOrigins.Open : row.Origin,
            };

    private static SpeakerVerse VerseOf(int bookId, int lxxRefId) => new(bookId, lxxRefId / 1000 % 1000, lxxRefId % 1000);

    private static SpeakerSourceRow? ValueOf(SpeakerStepWord step, SpeakerWord source)
    {
        if (source.Mark is { } mark)
        {
            return new SpeakerSourceRow(step.LxxRefId, step.Position, step.Occurrence, mark.SpeakerId, mark.AltSpeakerIds, SpeakerOrigins.Span);
        }

        return source.Depth >= 2 ? new SpeakerSourceRow(step.LxxRefId, step.Position, step.Occurrence, null, [], SpeakerOrigins.Open) : null;
    }
}
