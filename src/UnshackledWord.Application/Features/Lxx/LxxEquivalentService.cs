using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace UnshackledWord.Application.Features.Lxx;

/// <summary>
/// Writes the derived LXX columns of <c>MaculaHebrewTokens</c> (roadmap 0043.3) with <see cref="LxxEquivalentMatcher"/> and
/// <see cref="LxxStrongsFormNumbers"/>, book by book and only the rows whose value changes, so a repeated run on unchanged data writes nothing. The result
/// depends on the MACULA tokens, their STEP alignment, the Swete text and TBESG, so it runs after every import of one of them. While one of
/// them is missing it does nothing; the import that comes last brings the result, whatever the order.
/// </summary>
public sealed class LxxEquivalentService
{
    private const int FirstBook = 1;
    private const int LastBook = 39;

    private readonly ILxxEquivalentRepository _repository;
    private readonly ILogger<LxxEquivalentService> _logger;

    public LxxEquivalentService(ILxxEquivalentRepository repository, ILogger<LxxEquivalentService> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    /// <summary>Returns the number of token rows written.</summary>
    public async Task<int> MatchAllAsync(CancellationToken token = default)
    {
        if (!await _repository.HasInputAsync(token))
        {
            _logger.LogInformation("LXX equivalents not matched: MACULA's Greek columns, the LXX text or the Strong's lexicon are not imported yet");
            return 0;
        }

        var watch = Stopwatch.StartNew();
        var numbers = (await _repository.GetTbesgNumbersAsync(token)).Select(n => n.Number).ToHashSet();
        int written = 0, words = 0, forms = 0;
        for (var bookId = FirstBook; bookId <= LastBook; bookId++)
        {
            token.ThrowIfCancellationRequested();
            var tokens = await _repository.GetTokensAsync(bookId, token);
            if (tokens.Count == 0)
            {
                continue;
            }

            var values = Compute(tokens, await _repository.GetWordsAsync(bookId, token), numbers);
            words += values.Count(v => v.LxxWordId is not null);
            forms += values.Count(v => v.Form is not null && v.LxxWordId is null);

            var current = tokens.ToDictionary(t => t.TokenId, t => new LxxEquivalentValue(t.TokenId, t.Form, t.Strongs, t.LxxWordId), StringComparer.Ordinal);
            var changed = values.Where(v => v != current[v.TokenId]).ToList();
            if (changed.Count > 0)
            {
                written += await _repository.SaveAsync(changed, token);
            }
        }

        _logger.LogInformation("LXX equivalents matched in {Seconds:0.0} s: {Words} with the word, {Forms} with the form only, {Written} token rows written",
            watch.Elapsed.TotalSeconds, words, forms, written);
        return written;
    }

    /// <summary>The values of the derived columns for every token of a book (pure).</summary>
    public static IReadOnlyList<LxxEquivalentValue> Compute(IReadOnlyList<LxxEquivalentToken> tokens, IReadOnlyList<LxxEquivalentVerseWord> words,
        IReadOnlySet<int> tbesgNumbers)
    {
        var sources = tokens.ToDictionary(t => t.TokenId, t => t.SourceStrongs, StringComparer.Ordinal);
        return LxxEquivalentMatcher
            .Match(
                tokens.Select(t => new LxxEquivalentCell(t.TokenId, t.LxxRefId, t.SourceForm ?? "", t.Class == LxxEquivalentMatcher.HebrewArticleClass)).ToList(),
                words.Select(w => new LxxEquivalentWord(w.LxxWordId, w.LxxRefId, w.TextForm, w.Greek)).ToList())
            .Select(r => new LxxEquivalentValue(r.TokenId, r.Form, r.Form is null ? null : LxxStrongsFormNumbers.Resolve(sources[r.TokenId], tbesgNumbers), r.LxxWordId))
            .ToList();
    }
}
