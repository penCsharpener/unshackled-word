using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace UnshackledWord.Application.Features.Lxx;

/// <summary>One Hebrew morpheme with its MACULA <c>greek</c> cell and the LXX verse key of its aligned STEP word (roadmap 0043.2).</summary>
/// <param name="IsHebrewArticle">The morpheme is the definite article (<c>class</c> = <see cref="LxxEquivalentMatcher.HebrewArticleClass"/>).</param>
public sealed record LxxEquivalentCell(string TokenId, int? LxxRefId, string Greek, bool IsHebrewArticle);

/// <summary>One Swete word with the verse key of its <c>LxxVerses</c> row. The words of one key must come in reading order.</summary>
public sealed record LxxEquivalentWord(int LxxWordId, int LxxRefId, string TextForm, string Greek);

/// <summary>What the rule found for one cell. Only <see cref="Word"/> and <see cref="Form"/> are certain results.</summary>
public enum LxxEquivalentOutcome
{
    /// <summary>The cell is empty or holds something that is not one Greek word.</summary>
    NoCell,

    /// <summary>No aligned STEP word, or no LXX verse for its key.</summary>
    NoVerse,

    /// <summary>The form is missing in Swete or occurs there less often than in MACULA.</summary>
    Missing,

    /// <summary>The form occurs often enough, but the Swete words with this key are spelled differently.</summary>
    Ambiguous,

    /// <summary>The Swete word is a form of the article ὁ, but the Hebrew morpheme is not the definite article (roadmap 0043.3).</summary>
    Article,

    /// <summary>The Greek word is certain, its position in the verse is not.</summary>
    Form,

    /// <summary>Exactly this Swete word.</summary>
    Word,
}

/// <param name="Form">Swete's spelling without punctuation; null unless <see cref="Outcome"/> is <c>Word</c> or <c>Form</c>.</param>
/// <param name="LxxWordId">Set only for <see cref="LxxEquivalentOutcome.Word"/>.</param>
public sealed record LxxEquivalentResult(string TokenId, LxxEquivalentOutcome Outcome, string? Form = null, int? LxxWordId = null);

/// <summary>
/// The matching rule of roadmap 0043 (03-matching-and-model.md): MACULA's Greek is only a pointer to a word of the Swete verse with the same
/// <c>LxxRefId</c>. Daniel uses the Old Greek. No assignment by order, no guesses. Pure, thread-safe.
/// </summary>
public static class LxxEquivalentMatcher
{
    /// <summary>MACULA's <c>class</c> of the Hebrew definite article (type "definite article"; no other morpheme has it).</summary>
    public const string HebrewArticleClass = "art";

    private const string OldGreek = "og";

    // The τ forms are the article whatever their accent; keys as Key() writes them.
    private static readonly FrozenSet<string> ArticleKeys =
        new[] { "το", "του", "τω", "τον", "τα", "των", "τοισ", "τουσ", "τησ", "τη", "την", "ταισ", "τασ" }.ToFrozenSet(StringComparer.Ordinal);

    // Without τ only the accent tells the article (ὁ, ἡ, οἱ, αἱ) from the relative (ὅ, ἥ, οἵ, αἵ), ἤ and ᾗ. Bare letters are Swete's headings in capitals.
    private static readonly FrozenSet<string> ArticleForms =
        new[] { "ὁ", "ἡ", "οἱ", "αἱ", "ο", "η", "οι", "αι" }.Select(f => f.Normalize(NormalizationForm.FormC)).ToFrozenSet(StringComparer.Ordinal);

    /// <summary>One result per cell, in no particular order. Cells and words may span any number of verses.</summary>
    public static IReadOnlyList<LxxEquivalentResult> Match(IReadOnlyList<LxxEquivalentCell> cells, IReadOnlyList<LxxEquivalentWord> words)
    {
        var verses = words.Where(w => w.TextForm is "" or OldGreek).ToLookup(w => w.LxxRefId);
        var results = new List<LxxEquivalentResult>(cells.Count);
        foreach (var verse in cells.GroupBy(c => c.LxxRefId))
        {
            var keyed = verse.Select(c => (Cell: c, Key: IsCountingCell(c.Greek) ? Key(c.Greek) : null)).ToList();
            var cellCounts = keyed.Where(c => c.Key is not null).CountBy(c => c.Key!).ToDictionary(StringComparer.Ordinal);
            var swete = verse.Key is int refId
                ? verses[refId].ToLookup(w => Key(w.Greek), StringComparer.Ordinal)
                : null;

            foreach (var (cell, key) in keyed)
            {
                results.Add(key is null
                    ? new LxxEquivalentResult(cell.TokenId, LxxEquivalentOutcome.NoCell)
                    : swete is null || swete.Count == 0
                        ? new LxxEquivalentResult(cell.TokenId, LxxEquivalentOutcome.NoVerse)
                        : DropForeignArticle(cell, MatchCell(cell.TokenId, swete[key].ToList(), cellCounts[key])));
            }
        }

        return results;
    }

    /// <summary>
    /// A form of the Greek article, by its spelling in Swete. The relative pronoun differs from it by its accent only and is not one; an article that
    /// carries the acute of an enclitic (ὅ τε) looks like the relative and is not recognized.
    /// </summary>
    public static bool IsGreekArticle(string greek) => ArticleKeys.Contains(Key(greek)) || ArticleForms.Contains(LxxFormNormalizer.Normalize(greek));

    // MACULA gives the article of a Greek noun to prepositions, suffixes and nouns, too. That article renders nothing of theirs.
    private static LxxEquivalentResult DropForeignArticle(LxxEquivalentCell cell, LxxEquivalentResult result)
        => !cell.IsHebrewArticle && result.Form is not null && IsGreekArticle(result.Form)
            ? new LxxEquivalentResult(cell.TokenId, LxxEquivalentOutcome.Article)
            : result;

    private static LxxEquivalentResult MatchCell(string tokenId, List<LxxEquivalentWord> candidates, int cellCount)
    {
        if (candidates.Count == 0 || candidates.Count < cellCount)
        {
            return new LxxEquivalentResult(tokenId, LxxEquivalentOutcome.Missing);
        }

        if (candidates.Count == 1 && cellCount == 1)
        {
            return new LxxEquivalentResult(tokenId, LxxEquivalentOutcome.Word, StripPunctuation(candidates[0].Greek), candidates[0].LxxWordId);
        }

        var normal = LxxFormNormalizer.Normalize(candidates[0].Greek);
        if (candidates.Any(c => LxxFormNormalizer.Normalize(c.Greek) != normal))
        {
            return new LxxEquivalentResult(tokenId, LxxEquivalentOutcome.Ambiguous);
        }

        // Identical spellings are kept as written; otherwise (grave, capital) the normal form is the common one.
        var first = StripPunctuation(candidates[0].Greek);
        var form = candidates.All(c => StripPunctuation(c.Greek) == first) ? first : normal;
        return new LxxEquivalentResult(tokenId, LxxEquivalentOutcome.Form, form);
    }

    /// <summary>Only Greek letters, accents and the elision mark, with at least one letter.</summary>
    public static bool IsCountingCell(string? greek)
    {
        if (string.IsNullOrEmpty(greek))
        {
            return false;
        }

        var hasLetter = false;
        foreach (var c in greek.Normalize(NormalizationForm.FormD))
        {
            if (IsGreekLetter(c))
            {
                hasLetter = true;
            }
            else if (!IsElision(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                return false;
            }
        }

        return hasLetter;
    }

    /// <summary>The comparison key: letters only, no accents or breathings, lower case, ς = σ and ξ = χ (MACULA writes χ as ξ). Never shown.</summary>
    public static string Key(string greek)
    {
        var builder = new StringBuilder(greek.Length);
        foreach (var c in greek.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetter(c) && !IsElision(c))
            {
                builder.Append(char.ToLowerInvariant(c) switch
                {
                    'ς' => 'σ',
                    'ξ' => 'χ',
                    var lower => lower,
                });
            }
        }

        return builder.ToString();
    }

    /// <summary>The word as Swete spells it (case and accents kept), without punctuation and editorial marks.</summary>
    public static string StripPunctuation(string greek)
    {
        var builder = new StringBuilder(greek.Length);
        foreach (var c in greek.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetter(c) || IsElision(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private static bool IsGreekLetter(char c) => char.IsLetter(c) && c is (>= '\u0370' and <= '\u03FF') or (>= '\u1F00' and <= '\u1FFF') && !IsElision(c);

    // Koronis, psili, right single quote, modifier apostrophe, apostrophe
    private static bool IsElision(char c) => c is '\u1FBD' or '\u1FBF' or '\u2019' or '\u02BC' or '\'';
}
