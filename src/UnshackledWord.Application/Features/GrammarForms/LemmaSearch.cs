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

/// <summary>How often Elberfelder words render the words of a base Strong's number (<c>StatsStrongsRenderings</c>).</summary>
/// <param name="BaseStrongs"><c>G4592</c>, <c>H0226</c>.</param>
/// <param name="GermanKey">Lower-case German lemma, or several for a phrase ("und wunder").</param>
/// <param name="Pos">One tag per word of <paramref name="GermanKey"/>.</param>
/// <param name="Count">Original words rendered this way.</param>
public sealed record LemmaRenderingInfo(string BaseStrongs, string GermanKey, string Pos, int Count);

/// <summary>A lemma group with its search keys folded once (<see cref="LemmaSearch.Prepare"/>).</summary>
public sealed record LemmaSearchEntry(LemmaGroupInfo Group, string[] Keys, string Lemma, string Transliteration, string[] GlossWords,
    IReadOnlyDictionary<string, int> Renderings);

/// <summary>Filters and ranks the lemma groups for the Grammatik search (roadmap 0037.2); pure, the candidates come from <see cref="ILemmaFormsReadRepository"/>.</summary>
public static class LemmaSearch
{
    public const int DefaultTake = 20;
    public const int MaxTake = 50;

    /// <summary>A rendering word below this share of a number's translated words is left out: mostly alignment noise.</summary>
    public const int MinRenderingPercent = 3;

    private static readonly HashSet<string> ContentPos = ["NOUN", "PROPN", "VERB", "ADJ", "ADV"];
    private static readonly IReadOnlyDictionary<string, int> NoRenderings = new Dictionary<string, int>();

    /// <summary>
    /// Groups that match every token, ordered: exact Strong's match, then exact lemma or transliteration, then prefix matches (including a whole Elberfelder word),
    /// then matches on the start of an Elberfelder word only. Within a tier the more frequent first: for a match on an Elberfelder word, how often it is used.
    /// A Strong's token matches the base number or a variant (prefix when no letter suffix is typed); a word token matches lemma, transliteration or a gloss word by
    /// prefix, or an Elberfelder word that renders the number.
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
            .Select(e => (e.Group, Match: Match(e, query)))
            .Where(x => x.Match is not null)
            .OrderBy(x => x.Match!.Value.Tier)
            .ThenByDescending(x => x.Match!.Value.Weight)
            .ThenBy(x => x.Group.LemmaKey, StringComparer.Ordinal)
            .Take(take)
            .Select(x => x.Group)];
    }

    /// <summary>The search keys of each group, folded once.</summary>
    public static IReadOnlyList<LemmaSearchEntry> Prepare(IEnumerable<LemmaGroupInfo> groups, IEnumerable<LemmaRenderingInfo>? renderings = null)
    {
        var byStrongs = (renderings ?? []).GroupBy(r => r.BaseStrongs, StringComparer.Ordinal)
            .ToDictionary(x => x.Key, RenderingWords, StringComparer.Ordinal);

        return [.. groups.Select(g => new LemmaSearchEntry(
            g,
            [.. g.Variants.Prepend(g.BaseStrongs)],
            TranslitFolding.FoldScript(g.LemmaNoDiacritics.Length > 0 ? g.LemmaNoDiacritics : g.Lemma),
            TranslitFolding.Latin(g.Transliteration),
            [.. GlossWords(g.Gloss).Concat(GlossWords(g.GlossDe))],
            byStrongs.GetValueOrDefault(g.BaseStrongs, NoRenderings)))];
    }

    // Phrases count for their content words only: "und Wunder" must not make a number findable by "und"
    private static IReadOnlyDictionary<string, int> RenderingWords(IEnumerable<LemmaRenderingInfo> rows)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var total = 0;
        foreach (var row in rows)
        {
            total += row.Count;
            var words = row.GermanKey.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var tags = row.Pos.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var content = words.Length > 1 && words.Length == tags.Length ? words.Where((_, i) => ContentPos.Contains(tags[i])) : words;
            foreach (var word in content.Select(TranslitFolding.Fold).Where(w => w.Length > 0).Distinct())
            {
                counts[word] = counts.GetValueOrDefault(word) + row.Count;
            }
        }

        return counts.Where(x => x.Value * 100 >= total * MinRenderingPercent).ToDictionary(StringComparer.Ordinal);
    }

    /// <summary>0 exact Strong's, 1 exact lemma/transliteration, 2 prefix, 3 start of an Elberfelder word; null when a token does not match.</summary>
    public static int? Tier(LemmaGroupInfo g, LemmaSearchQuery query) => Match(Prepare([g])[0], query)?.Tier;

    private static (int Tier, int Weight)? Match(LemmaSearchEntry e, LemmaSearchQuery query)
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
        var renderingStartOnly = false;
        var renderingCount = 0;
        for (var i = 0; i < query.Words.Count; i++)
        {
            var word = query.Words[i];
            var latin = query.LatinWords[i];
            var exact = lemma == word || (translit.Length > 0 && translit == latin);
            var prefix = exact || lemma.StartsWith(word, StringComparison.Ordinal) || (translit.Length > 0 && translit.StartsWith(latin, StringComparison.Ordinal))
                || glossWords.Any(w => w.StartsWith(word, StringComparison.Ordinal));
            var rendered = 0;
            var started = 0;
            foreach (var (german, count) in e.Renderings)
            {
                if (german == word)
                {
                    rendered += count;
                }

                if (german.StartsWith(word, StringComparison.Ordinal))
                {
                    started += count;
                }
            }

            if (!prefix && started == 0)
            {
                return null;
            }

            renderingStartOnly |= !prefix && rendered == 0;
            renderingCount = Math.Max(renderingCount, rendered > 0 ? rendered : started);

            exactWords &= exact;
        }

        var weight = renderingCount > 0 ? renderingCount : e.Group.Total;
        if (exactStrongs)
        {
            return (0, weight);
        }

        if (exactWords)
        {
            return (1, weight);
        }

        return (renderingStartOnly ? 3 : 2, weight);
    }

    private static IEnumerable<string> GlossWords(string? gloss) =>
        string.IsNullOrWhiteSpace(gloss)
            ? []
            : gloss.Split([' ', ',', ';', '/', '(', ')', '-', '.'], StringSplitOptions.RemoveEmptyEntries).Select(w => TranslitFolding.Fold(w)).Where(w => w.Length > 0);
}
