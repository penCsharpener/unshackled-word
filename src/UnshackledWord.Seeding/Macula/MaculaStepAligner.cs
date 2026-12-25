using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UnshackledWord.Application.Features.Macula;

namespace UnshackledWord.Seeding.Macula;

/// <summary>One MACULA word: the tokens that make it up (Greek: one; Hebrew: the morphemes of one <c>!N</c> word) and their joined text.</summary>
public sealed record MaculaWord(IReadOnlyList<string> TokenIds, string Text);

/// <summary>The aligned STEP word of every MACULA word of one verse; <see cref="StepWordIds"/> has one entry per MACULA word (null = no counterpart).</summary>
public sealed record MaculaVerseAlignment(IReadOnlyList<int?> StepWordIds);

/// <summary>
/// Aligns the MACULA words of a verse with the STEP words of the same verse (roadmap 0033.4, 03-import-and-model.md "Alignment"). Pure.
/// Both sides are normalized (Greek: NFD without combining marks, lower case, final sigma folded, letters only; Hebrew: the 22 consonants, final forms folded)
/// and matched with a longest-common-subsequence diff, so a word one text has and the other lacks (a TR-only word, a different spelling) stays unmatched
/// without shifting its neighbours. Hebrew morphemes are joined per <c>!N</c> word first. Words that normalize to nothing never match. The section marks STEP
/// appends to Hebrew words are left out of the comparison (<see cref="WithoutSectionMarks"/>); the speaker import (roadmap 0041.3) aligns through here too.
/// </summary>
public static partial class MaculaStepAligner
{
    [GeneratedRegex(@"(\s+[ספ׆])+\s*$")]
    private static partial Regex SectionMarks();

    /// <summary>STEP appends the Hebrew section marks (a lone samek, pe or nun) to the last word of a paragraph; their letters would spoil the comparison.</summary>
    public static string WithoutSectionMarks(string stepText) => SectionMarks().Replace(stepText, string.Empty);

    /// <summary>Greek: NFD, no combining marks, lower case, final sigma to sigma, letters only.</summary>
    public static string NormalizeGreek(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || !char.IsLetter(c))
            {
                continue;
            }

            var lower = char.ToLowerInvariant(c);
            builder.Append(lower == 'ς' ? 'σ' : lower);
        }

        return builder.ToString();
    }

    /// <summary>Hebrew: only the consonants (U+05D0 to U+05EA), final forms folded to the medial letter (ך כ, ם מ, ן נ, ף פ, ץ צ).</summary>
    public static string NormalizeHebrew(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is < 'א' or > 'ת')
            {
                continue;
            }

            builder.Append(c switch
            {
                'ך' => 'כ',
                'ם' => 'מ',
                'ן' => 'נ',
                'ף' => 'פ',
                'ץ' => 'צ',
                _ => c,
            });
        }

        return builder.ToString();
    }

    public static string Normalize(string text, bool hebrew) => hebrew ? NormalizeHebrew(text) : NormalizeGreek(text);

    /// <summary>
    /// Groups the tokens of one verse (in token order) to words by their word number: a Greek word is one token, a Hebrew word its morphemes joined.
    /// </summary>
    public static List<MaculaWord> GroupWords(IEnumerable<MaculaAlignToken> verseTokens)
    {
        var words = new List<MaculaWord>();
        var ids = new List<string>();
        var text = new StringBuilder();
        var current = int.MinValue;
        foreach (var token in verseTokens)
        {
            if (token.WordNo != current && ids.Count > 0)
            {
                words.Add(new MaculaWord(ids.ToArray(), text.ToString()));
                ids.Clear();
                text.Clear();
            }

            current = token.WordNo;
            ids.Add(token.Id);
            text.Append(token.Text);
        }

        if (ids.Count > 0)
        {
            words.Add(new MaculaWord(ids.ToArray(), text.ToString()));
        }

        return words;
    }

    /// <summary>Aligns one verse. The STEP words must be in text order.</summary>
    public static MaculaVerseAlignment AlignVerse(IReadOnlyList<MaculaWord> maculaWords, IReadOnlyList<StepAlignWord> stepWords, bool hebrew)
    {
        var left = maculaWords.Select(w => Normalize(w.Text, hebrew)).ToArray();
        var right = stepWords.Select(w => Normalize(hebrew ? WithoutSectionMarks(w.Text) : w.Text, hebrew)).ToArray();
        var matched = Match(left, right);
        var result = new int?[left.Length];
        for (var i = 0; i < left.Length; i++)
        {
            result[i] = matched[i] >= 0 ? stepWords[matched[i]].Id : null;
        }

        return new MaculaVerseAlignment(result);
    }

    /// <summary>
    /// The longest common subsequence of two normalized word lists: for every left index the matched right index, or -1. Empty strings never match.
    /// A common prefix and suffix are taken first, the table only covers what is left in the middle.
    /// </summary>
    public static int[] Match(IReadOnlyList<string> left, IReadOnlyList<string> right)
    {
        var result = new int[left.Count];
        Array.Fill(result, -1);

        var start = 0;
        while (start < left.Count && start < right.Count && left[start].Length > 0 && left[start] == right[start])
        {
            result[start] = start;
            start++;
        }

        var endLeft = left.Count;
        var endRight = right.Count;
        while (endLeft > start && endRight > start && left[endLeft - 1].Length > 0 && left[endLeft - 1] == right[endRight - 1])
        {
            endLeft--;
            endRight--;
            result[endLeft] = endRight;
        }

        var n = endLeft - start;
        var m = endRight - start;
        if (n == 0 || m == 0)
        {
            return result;
        }

        var table = new int[(n + 1) * (m + 1)];
        var width = m + 1;
        for (var i = n - 1; i >= 0; i--)
        {
            for (var j = m - 1; j >= 0; j--)
            {
                var a = left[start + i];
                table[i * width + j] = a.Length > 0 && a == right[start + j]
                    ? table[(i + 1) * width + j + 1] + 1
                    : Math.Max(table[(i + 1) * width + j], table[i * width + j + 1]);
            }
        }

        var x = 0;
        var y = 0;
        while (x < n && y < m)
        {
            var a = left[start + x];
            if (a.Length > 0 && a == right[start + y])
            {
                result[start + x] = start + y;
                x++;
                y++;
            }
            else if (table[(x + 1) * width + y] >= table[x * width + y + 1])
            {
                x++;
            }
            else
            {
                y++;
            }
        }

        return result;
    }
}
