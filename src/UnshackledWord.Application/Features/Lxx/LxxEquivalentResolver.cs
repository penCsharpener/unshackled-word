using UnshackledWord.Domain.WebApi.Elberfelder.GetWordDetail;
using UnshackledWord.Domain.WebApi.Lxx;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Application.Features.Lxx;

/// <summary>
/// The Greek equivalents of Hebrew words with their precedence (roadmap 0043.4/0043.5, 03-matching-and-model.md): a confirmed link of the Hebrew or the LXX word
/// beats MACULA for both words, a confirmed tag replaces MACULA's Strong's number. Callers check the role first.
/// </summary>
public sealed class LxxEquivalentResolver
{
    public const string Macula = "macula";
    public const string Confirmed = "confirmed";

    private const string OldGreek = "og";
    private const string Theodotion = "th";

    private readonly ILxxEquivalentReadRepository _repository;

    public LxxEquivalentResolver(ILxxEquivalentReadRepository repository)
    {
        _repository = repository;
    }

    /// <summary>Sets <c>Lxx</c> on every Hebrew reading with a certain equivalent; Greek readings cost no query.</summary>
    public async Task AddToAsync(GetWordDetailResponse detail, CancellationToken token = default)
    {
        var readings = detail.Readings.Where(r => r.Language != "greek").ToList();
        if (readings.Count == 0)
        {
            return;
        }

        var equivalents = Resolve(await _repository.GetByStepWordIdsAsync(readings.Select(r => r.StepWordId).Distinct().ToList(), token));
        foreach (var reading in readings)
        {
            reading.Lxx = equivalents.GetValueOrDefault(reading.StepWordId);
        }
    }

    /// <summary>
    /// Sets <c>MaculaHebrewWordIds</c> on the words of an LXX chapter (roadmap 0043.5). A field of its own: <c>HebrewWordIds</c> also decides speaker
    /// colours, which MACULA must not change.
    /// </summary>
    public async Task AddToAsync(GetLxxChapterResponse chapter, CancellationToken token = default)
    {
        var words = chapter.Verses.SelectMany(v => v.Units).SelectMany(u => u.Words).ToList();
        if (words.Count == 0)
        {
            return;
        }

        var links = (await _repository.GetMaculaLinksAsync(words.Select(w => w.Id).ToList(), token))
            .Where(l => !l.LxxWordHasConfirmedLink && !l.HebrewWordHasConfirmedLink)
            .ToLookup(l => l.LxxWordId, l => l.StepWordId);
        foreach (var word in words.Where(w => links.Contains(w.Id)))
        {
            word.MaculaHebrewWordIds = links[word.Id].ToList();
        }
    }

    /// <summary>
    /// Sets MACULA's Hebrew words and the difference flag on the words of the LXX review page (roadmap 0043.7). No precedence here: the page compares both
    /// sources, so MACULA's link stays next to a confirmed one.
    /// </summary>
    public async Task AddToAsync(LxxReviewChapterResponse chapter, CancellationToken token = default)
    {
        var words = chapter.Units.SelectMany(u => u.Words).ToList();
        if (words.Count == 0)
        {
            return;
        }

        var links = (await _repository.GetMaculaLinksAsync(words.Select(w => w.Id).ToList(), token)).ToLookup(l => l.LxxWordId, l => l.StepWordId);
        foreach (var word in words.Where(w => links.Contains(w.Id)))
        {
            word.MaculaHebrewWordIds = links[word.Id].ToList();
            word.DiffersFromMacula = word.LinksConfirmed && Differs(word.HebrewWordIds, word.MaculaHebrewWordIds) ? true : null;
        }
    }

    /// <summary>
    /// True when MACULA leads to a Hebrew word our confirmed links of the same LXX word do not have. A word without confirmed links does not differ. Further
    /// links of ours are no difference: MACULA gives an LXX word one Hebrew word at most.
    /// </summary>
    public static bool Differs(IReadOnlyCollection<int> confirmed, IReadOnlyCollection<int> macula) =>
        confirmed.Count > 0 && macula.Any(id => !confirmed.Contains(id));

    /// <summary>The equivalents by STEP word id; a word without a certain one is missing.</summary>
    public static IReadOnlyDictionary<int, LxxEquivalentsResponse> Resolve(LxxEquivalentRows rows)
    {
        var result = new Dictionary<int, LxxEquivalentsResponse>();
        foreach (var links in rows.Confirmed.GroupBy(r => r.StepWordId))
        {
            // Daniel can have links in both text forms; one line shows one of them, the Old Greek as for MACULA.
            var hasOldGreek = links.Any(l => l.TextForm == OldGreek);
            result[links.Key] = new LxxEquivalentsResponse
            {
                Source = Confirmed,
                Items = links
                    .Where(l => !hasOldGreek || l.TextForm != Theodotion)
                    .Select(l => ToItem(l, null, LxxEquivalentMatcher.StripPunctuation(l.Greek), l.ConfirmedStrongs, l.LxxWordId))
                    .ToList(),
            };
        }

        foreach (var tokens in rows.Tokens.Where(t => !t.LxxWordHasConfirmedLink).GroupBy(t => t.StepWordId))
        {
            if (!result.ContainsKey(tokens.Key))
            {
                result[tokens.Key] = new LxxEquivalentsResponse
                {
                    Source = Macula,
                    Items = tokens.Select(t => ToItem(t, t.Original, t.Form, t.ConfirmedStrongs ?? t.Strongs, t.LxxWordId)).ToList(),
                };
            }
        }

        return result;
    }

    /// <summary>
    /// The Greek word of the main word of every Hebrew word (roadmap 0043.6): one result per word, so that counts add up to the occurrences. Prefixes,
    /// articles and pronouns do not count. Same precedence as <see cref="Resolve"/>.
    /// </summary>
    public static IReadOnlyList<LxxMainWord> ResolveMainWords(LxxMainWordRows rows)
    {
        var links = rows.Confirmed.ToLookup(l => l.StepWordId);
        return rows.Tokens
            .GroupBy(t => t.StepWordId)
            .Select(g =>
            {
                var first = g.First();
                var tokens = g.Where(t => t.IsContent).ToList();
                var (result, strongs) = tokens.Count == 0 ? (LxxMainWordResult.NotContent, null)
                    : links.Contains(g.Key) ? FromLinks(links[g.Key].ToList(), tokens)
                    : FromMacula(tokens);
                return new LxxMainWord(first.LxxRefId, first.HebrewStrongs, result, strongs);
            })
            .ToList();
    }

    private static (LxxMainWordResult Result, string? Strongs) FromMacula(IReadOnlyList<LxxMainWordTokenRow> tokens)
    {
        var certain = tokens.Where(t => t.HasForm && !t.LxxWordHasConfirmedLink).ToList();
        var strongs = certain.Select(t => t.ConfirmedStrongs ?? t.Strongs).FirstOrDefault(s => s is not null);
        return certain.Count == 0 ? (LxxMainWordResult.Nothing, null) : WithNumber(strongs);
    }

    /// <summary>Confirmed links belong to the whole word (ΕΝ and ΑΡΧΗ for בְּרֵאשִׁית): the content word among them counts, and nothing when it is not clear.</summary>
    private static (LxxMainWordResult Result, string? Strongs) FromLinks(List<LxxMainWordLinkRow> links, IReadOnlyList<LxxMainWordTokenRow> tokens)
    {
        if (links.Any(l => l.TextForm == OldGreek))
        {
            links.RemoveAll(l => l.TextForm == Theodotion);
        }

        // An LXX word without a confirmed tag may be the content word, so it stays a candidate.
        var candidates = links.Where(l => l.Morphology is null || IsContentMorphology(l.Morphology)).ToList();
        if (candidates.Count > 1)
        {
            candidates = candidates.Where(l => tokens.Any(t => t.LxxWordId == l.LxxWordId)).ToList();
        }

        return candidates.Count == 1 ? WithNumber(candidates[0].ConfirmedStrongs) : (LxxMainWordResult.Nothing, null);
    }

    private static bool IsContentMorphology(string morphology) => morphology.Split('-')[0] is "N" or "V" or "A" or "ADV";

    private static (LxxMainWordResult Result, string? Strongs) WithNumber(string? strongs) =>
        strongs is null ? (LxxMainWordResult.NoNumber, null) : (LxxMainWordResult.Number, strongs);

    private static LxxEquivalentResponse ToItem(LxxEquivalentUnitRow unit, string? original, string greek, string? strongs, int? lxxWordId)
    {
        var item = new LxxEquivalentResponse { Original = original, Greek = greek, Strongs = strongs, LxxWordId = lxxWordId };
        if (unit is { BibleBookId: { } book, Chapter: { } chapter, Verse: { } verse, Subverse: { } subverse })
        {
            item.Ref = LxxChapterReadService.FormatRef(book, chapter, verse, subverse);
            var differs = subverse > 0 || (unit.ReaderHebRefId is { } reader && reader % 1_000_000 != chapter * 1_000 + verse);
            item.RefDiffers = differs ? true : null;
        }

        return item;
    }
}

public enum LxxMainWordResult
{
    /// <summary>The word has no content morpheme, or MACULA does not have it.</summary>
    NotContent,

    /// <summary>No certain equivalent.</summary>
    Nothing,

    /// <summary>The Greek word is certain, its Strong's number is unknown.</summary>
    NoNumber,

    Number,
}

/// <param name="Strongs">Greek number; set only for <see cref="LxxMainWordResult.Number"/>.</param>
public sealed record LxxMainWord(int LxxRefId, string? HebrewStrongs, LxxMainWordResult Result, string? Strongs);
