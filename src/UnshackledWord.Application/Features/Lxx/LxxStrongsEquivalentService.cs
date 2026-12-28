using FluentValidation;
using UnshackledWord.Application.Features.StrongsStats;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Elberfelder.GetStrongsEquivalents;

namespace UnshackledWord.Application.Features.Lxx;

/// <summary>Counts the Septuagint equivalents per Strong's number in both directions (roadmap 0043.6); live, without a statistics table.</summary>
public sealed class LxxStrongsEquivalentService
{
    private readonly ILxxEquivalentReadRepository _equivalents;
    private readonly IStrongsLexiconRepository _lexicon;

    public LxxStrongsEquivalentService(ILxxEquivalentReadRepository equivalents, IStrongsLexiconRepository lexicon)
    {
        _equivalents = equivalents;
        _lexicon = lexicon;
    }

    /// <summary>Null when the input is not a Strong's number.</summary>
    public async Task<GetStrongsEquivalentsResponse?> GetAsync(string strongs, CancellationToken token = default)
    {
        if (!StrongsNumber.TryNormalize(strongs, out var normalized, out var hebrew))
        {
            return null;
        }

        var parsed = StrongsNumber.Parse(normalized).Value!.Value;
        return hebrew ? await GetHebrewAsync(normalized, parsed, token) : await GetGreekAsync(parsed with { Extra = null }, token);
    }

    private async Task<GetStrongsEquivalentsResponse> GetHebrewAsync(string normalized, StrongsNumber parsed, CancellationToken token)
    {
        var response = new GetStrongsEquivalentsResponse { Strongs = normalized, Language = "hebrew" };
        var keys = StrongsMatchKeys.Resolve(normalized, parsed, await _lexicon.GetEntriesAsync(parsed, token));
        var words = LxxEquivalentResolver.ResolveMainWords(await _equivalents.GetMainWordsOfHebrewAsync(keys, token));
        var contentCount = words.Count(w => w.Result != LxxMainWordResult.NotContent);
        if (!IsMostlyContent(contentCount, words.Count) || words.Count == 0)
        {
            return response;
        }

        // Confirmed tags name a variant (G1093G), MACULA never does (G1093).
        response.Items = await CountAsync(words.Where(w => w.Strongs is not null).Select(w => (BaseNumber(w.Strongs!), w.LxxRefId)), false, token);
        response.OccurrenceCount = words.Count;
        response.WithoutStrongs = words.Count(w => w.Result == LxxMainWordResult.NoNumber);
        response.WithoutResult = words.Count(w => w.Result is LxxMainWordResult.Nothing or LxxMainWordResult.NotContent);
        return response;
    }

    private async Task<GetStrongsEquivalentsResponse> GetGreekAsync(StrongsNumber number, CancellationToken token)
    {
        var normalized = number.ToString();
        var response = new GetStrongsEquivalentsResponse { Strongs = normalized, Language = "greek" };
        var keys = StrongsMatchKeys.Resolve(normalized, number, await _lexicon.GetEntriesAsync(number, token));
        var share = await _equivalents.GetContentShareAsync(keys, token);
        if (!IsMostlyContent(share.Content, share.Total))
        {
            return response;
        }

        var words = LxxEquivalentResolver.ResolveMainWords(await _equivalents.GetMainWordsOfGreekAsync(keys, token));
        response.Items = await CountAsync(
            words.Where(w => w.Strongs is not null && BaseNumber(w.Strongs) == normalized && !string.IsNullOrEmpty(w.HebrewStrongs)).Select(w => (w.HebrewStrongs!, w.LxxRefId)), true, token);
        return response;
    }

    /// <summary>A preposition or an article gets no list, although MACULA classes a few of its places as a noun or adverb.</summary>
    private static bool IsMostlyContent(int content, int total) => content * 2 >= total;

    private static string BaseNumber(string strongs) => (StrongsNumber.Parse(strongs).Value is { } number ? number with { Extra = null } : default(StrongsNumber?))?.ToString() ?? strongs;

    private async Task<List<StrongsEquivalentResponse>> CountAsync(IEnumerable<(string Strongs, int LxxRefId)> pairs, bool hebrew, CancellationToken token)
    {
        var items = pairs
            .GroupBy(p => p.Strongs)
            .Select(g => new StrongsEquivalentResponse { Strongs = g.Key, Count = g.Count(), VerseCount = g.Select(p => p.LxxRefId).Distinct().Count() })
            .OrderByDescending(i => i.Count)
            .ThenBy(i => i.Strongs, StringComparer.Ordinal)
            .ToList();
        if (items.Count == 0)
        {
            return items;
        }

        var numbers = items.Select(i => StrongsNumber.Parse(i.Strongs).Value?.Number).OfType<int>().Distinct().ToList();
        var entries = (await _equivalents.GetLexiconAsync(numbers, hebrew, token)).ToLookup(e => e.Number);
        foreach (var item in items)
        {
            if (StrongsNumber.Parse(item.Strongs).Value is not { } number)
            {
                continue;
            }

            var variants = entries[number.Number].ToList();
            if (variants.FirstOrDefault(e => (e.Extra ?? "") == (number.Extra ?? "")) is { } exact)
            {
                (item.Lemma, item.Transliteration, item.Gloss) = (exact.OriginalWord, exact.Transliteration, exact.Gloss);
                continue;
            }

            // Not in the lexicon in this spelling (G2962, H0430J): only what all variants of the number have in common ("lord: God", "lord: master").
            item.Lemma = Common(variants, e => e.OriginalWord);
            item.Transliteration = item.Lemma is null ? null : Common(variants, e => e.Transliteration);
            item.Gloss = Common(variants, e => e.Gloss.Split(':')[0].Trim());
        }

        return items;
    }

    private static string? Common(IReadOnlyList<LexiconEntry> variants, Func<LexiconEntry, string> select) =>
        variants.Select(select).Distinct().Take(2).ToList() is [var single] ? single : null;
}

public sealed class GetStrongsEquivalentsRequestValidator : AbstractValidator<GetStrongsEquivalentsRequest>
{
    public GetStrongsEquivalentsRequestValidator()
    {
        RuleFor(x => x.Strongs)
            .Must(s => StrongsNumber.TryNormalize(s, out _, out _))
            .WithMessage("Strong's number must look like 'G26' or 'H1254A'.");
    }
}
