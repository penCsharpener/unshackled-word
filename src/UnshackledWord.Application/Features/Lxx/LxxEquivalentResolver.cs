using UnshackledWord.Domain.WebApi.Elberfelder.GetWordDetail;
using UnshackledWord.Domain.WebApi.Lxx;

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
