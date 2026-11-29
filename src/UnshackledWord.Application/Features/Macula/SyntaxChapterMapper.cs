using UnshackledWord.Domain.WebApi.Syntax;

namespace UnshackledWord.Application.Features.Macula;

/// <summary>
/// Pure mapping of MACULA token rows to the per-STEP-word syntax of a chapter (roadmap 0033.5). One STEP word is one Greek token or, in Hebrew, several
/// morphemes (prefix, stem, suffix, an implied article). The word shows the link that leaves the word: of the morphemes whose head lies in another word
/// (or that are a sentence root), the one with the highest morpheme number, which is the stem for a prefixed word and the first link of a conjunction
/// plus noun that points to the preceding conjunct. Links between morphemes of the same word are not shown (as decided in 03-import-and-model.md).
/// Referents and subjects are the union over all morphemes (Gen 1:11 has its referent on morpheme 3).
/// </summary>
public static class SyntaxChapterMapper
{
    public static GetSyntaxChapterResponse Build(int bibleBookId, int chapter, bool hebrew, SyntaxChapterRows rows)
    {
        var response = new GetSyntaxChapterResponse
        {
            BibleBookId = bibleBookId,
            Chapter = chapter,
            Language = hebrew ? MaculaLanguages.Hebrew : MaculaLanguages.Greek,
        };

        var targets = rows.Targets.GroupBy(t => t.TokenId).ToDictionary(g => g.Key, g => g.First());

        // Rows come in text order; keep it (verse, position, word), and the morphemes of a word by number.
        var words = rows.Tokens
            .GroupBy(t => (t.LxxRefId, t.Position, t.StepWordId))
            .OrderBy(g => g.Key.LxxRefId)
            .ThenBy(g => g.Key.Position)
            .ThenBy(g => g.Key.StepWordId);

        foreach (var verse in words.GroupBy(g => g.Key.LxxRefId))
        {
            response.Verses.Add(new SyntaxVerseResponse
            {
                HebRefId = verse.Key,
                Verse = verse.Key % 1_000,
                Words = verse.Select(g => BuildWord(g.Key.StepWordId, g.OrderBy(t => t.MorphemeNo ?? 0).ThenBy(t => t.TokenId, StringComparer.Ordinal).ToList(), targets)).ToList(),
            });
        }

        return response;
    }

    private static SyntaxWordResponse BuildWord(int stepWordId, List<SyntaxTokenRow> tokens, Dictionary<string, SyntaxTargetRow> targets)
    {
        var representative = Representative(stepWordId, tokens, targets);
        var head = representative.HeadId is not null && targets.TryGetValue(representative.HeadId, out var headRow)
            ? ToTarget(headRow)
            : null;

        var referents = Resolve(stepWordId, tokens.SelectMany(t => t.ReferentIds ?? []), targets);
        var subjects = Resolve(stepWordId, tokens.SelectMany(t => t.SubjectRefIds ?? []), targets);

        return new SyntaxWordResponse
        {
            StepWordId = stepWordId,
            Relation = representative.Relation,
            Head = head,
            HeadElided = representative.HeadElided && head is not null ? true : null,
            Referents = referents.Count == 0 ? null : referents,
            SubjectRefs = subjects.Count == 0 ? null : subjects,
        };
    }

    private static SyntaxTokenRow Representative(int stepWordId, List<SyntaxTokenRow> tokens, Dictionary<string, SyntaxTargetRow> targets)
    {
        var leaving = tokens.Where(t => t.HeadId is null
                                        || !targets.TryGetValue(t.HeadId, out var head)
                                        || head.StepWordId != stepWordId).ToList();
        return (leaving.Count > 0 ? leaving : tokens)[^1];
    }

    private static List<SyntaxTargetResponse> Resolve(int stepWordId, IEnumerable<string> ids, Dictionary<string, SyntaxTargetRow> targets)
    {
        var result = new List<SyntaxTargetResponse>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            if (!seen.Add(id) || !targets.TryGetValue(id, out var row) || row.StepWordId == stepWordId)
            {
                continue;
            }

            result.Add(ToTarget(row));
        }

        return result;
    }

    /// <summary>An aligned target speaks Elberfelder counting and the STEP text, an unaligned one MACULA's counting and text.</summary>
    private static SyntaxTargetResponse ToTarget(SyntaxTargetRow row)
    {
        if (row.StepWordId is { } stepWordId && row.StepRefId is { } refId)
        {
            return new SyntaxTargetResponse
            {
                StepWordId = stepWordId,
                BibleBookId = refId / 1_000_000,
                Chapter = refId / 1_000 % 1_000,
                Verse = refId % 1_000,
                Form = row.StepText ?? row.Text,
            };
        }

        return new SyntaxTargetResponse { BibleBookId = row.BibleBookId, Chapter = row.Chapter, Verse = row.Verse, Form = row.Text };
    }
}
