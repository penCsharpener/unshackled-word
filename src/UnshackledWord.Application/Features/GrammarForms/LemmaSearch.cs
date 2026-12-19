using UnshackledWord.Domain.Models.DataQuality;

namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>A <c>LemmaFormGroups</c> row with the German gloss of its base Strong's number (vocab meanings), as read by the public Grammatik reads.</summary>
public sealed record LemmaGroupInfo(
    int Id,
    string Language,
    string LemmaKey,
    string BaseStrongs,
    string Lemma,
    string LemmaNoDiacritics,
    string Transliteration,
    string Gloss,
    string? GlossDe,
    string PartOfSpeech,
    string[] Variants,
    int CountNt,
    int CountOt,
    int CountLxxConfirmed,
    int CountLxxProposed)
{
    public int Total => CountNt + CountOt + CountLxxConfirmed + CountLxxProposed;
}

/// <summary>One <c>LemmaForms</c> row of a group as stored.</summary>
public sealed record LemmaFormInfo(
    string ParadigmGroup,
    string Code,
    string Strongs,
    string Corpus,
    string Status,
    string? Tense,
    string? Voice,
    string? Mood,
    string? Person,
    string? Number,
    string? Gender,
    string? Case,
    string? Degree,
    string? Stem,
    string? HebrewForm,
    string? State,
    string? Suffix,
    string Form,
    string FormKey,
    string[] Spellings,
    int Occurrences);

/// <summary>A lemma group with its search keys folded once (<see cref="LemmaSearch.Prepare"/>).</summary>
public sealed record LemmaSearchEntry(LemmaGroupInfo Group, string[] Keys, string Lemma, string Transliteration, string[] GlossWords);

/// <summary>Filters and ranks the lemma groups for the Grammatik search (roadmap 0037.2); pure, the candidates come from <see cref="ILemmaFormsReadRepository"/>.</summary>
public static class LemmaSearch
{
    public const int DefaultTake = 20;
    public const int MaxTake = 50;

    /// <summary>
    /// Groups that match every token, ordered: exact Strong's match, then exact lemma or transliteration, then prefix matches; within a tier the more frequent first.
    /// A Strong's token matches the base number or a variant (prefix when no letter suffix is typed); a word token matches lemma, transliteration or a gloss word by prefix.
    /// </summary>
    public static IReadOnlyList<LemmaGroupInfo> Rank(IEnumerable<LemmaGroupInfo> candidates, LemmaSearchQuery query, int take) =>
        Rank(Prepare(candidates), query, take);

    /// <summary>Same as the overload over groups, on entries whose folded lemma, transliteration and gloss words <see cref="Prepare"/> computed once (the search endpoint caches them).</summary>
    public static IReadOnlyList<LemmaGroupInfo> Rank(IReadOnlyList<LemmaSearchEntry> candidates, LemmaSearchQuery query, int take)
    {
        if (query.IsEmpty)
        {
            return [];
        }

        take = Math.Clamp(take, 1, MaxTake);

        return [.. candidates
            .Select(e => (e.Group, Tier: Tier(e, query)))
            .Where(x => x.Tier is not null)
            .OrderBy(x => x.Tier)
            .ThenByDescending(x => x.Group.Total)
            .ThenBy(x => x.Group.LemmaKey, StringComparer.Ordinal)
            .Take(take)
            .Select(x => x.Group)];
    }

    /// <summary>The search keys of each group, folded once.</summary>
    public static IReadOnlyList<LemmaSearchEntry> Prepare(IEnumerable<LemmaGroupInfo> groups) =>
        [.. groups.Select(g => new LemmaSearchEntry(
            g,
            [.. g.Variants.Prepend(g.BaseStrongs)],
            TranslitFolding.FoldScript(g.LemmaNoDiacritics.Length > 0 ? g.LemmaNoDiacritics : g.Lemma),
            TranslitFolding.Latin(g.Transliteration),
            [.. GlossWords(g.Gloss).Concat(GlossWords(g.GlossDe))]))];

    /// <summary>0 exact Strong's, 1 exact lemma/transliteration, 2 prefix; null when a token does not match.</summary>
    public static int? Tier(LemmaGroupInfo g, LemmaSearchQuery query) => Tier(Prepare([g])[0], query);

    private static int? Tier(LemmaSearchEntry e, LemmaSearchQuery query)
    {
        var keys = e.Keys;
        var exactStrongs = false;
        foreach (var token in query.Strongs)
        {
            if (!keys.Any(token.Matches))
            {
                return null;
            }

            exactStrongs |= keys.Any(token.IsExact);
        }

        var lemma = e.Lemma;
        var translit = e.Transliteration;
        var glossWords = e.GlossWords;
        var exactWords = query.Words.Count > 0;
        for (var i = 0; i < query.Words.Count; i++)
        {
            var word = query.Words[i];
            var latin = query.LatinWords[i];
            var exact = lemma == word || (translit.Length > 0 && translit == latin);
            var prefix = exact || lemma.StartsWith(word, StringComparison.Ordinal) || (translit.Length > 0 && translit.StartsWith(latin, StringComparison.Ordinal))
                || glossWords.Any(w => w.StartsWith(word, StringComparison.Ordinal));
            if (!prefix)
            {
                return null;
            }

            exactWords &= exact;
        }

        if (exactStrongs)
        {
            return 0;
        }

        return exactWords ? 1 : 2;
    }

    private static IEnumerable<string> GlossWords(string? gloss) =>
        string.IsNullOrWhiteSpace(gloss)
            ? []
            : gloss.Split([' ', ',', ';', '/', '(', ')', '-', '.'], StringSplitOptions.RemoveEmptyEntries).Select(w => TranslitFolding.Fold(w)).Where(w => w.Length > 0);
}
