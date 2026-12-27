using UnshackledWord.Application.Features.Lxx;
using UnshackledWord.Application.Features.Revision;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Elberfelder.GetOriginalText;

namespace UnshackledWord.Application.Features.OriginalText;

/// <summary>
/// The original text of a whole book for the book view (roadmap 0042). Words, verse mapping and order are those of <c>chapterOriginals</c>
/// and the LXX chapter read, reduced to what a page needs.
/// </summary>
public sealed class OriginalTextService : IOriginalTextService
{
    private const int LastHebrewBookId = 39;

    private readonly IVerseMappingRepository _repository;
    private readonly IGreekEditionRepository _editions;
    private readonly ILxxReadRepository _lxx;

    public OriginalTextService(IVerseMappingRepository repository, IGreekEditionRepository editions, ILxxReadRepository lxx)
    {
        _repository = repository;
        _editions = editions;
        _lxx = lxx;
    }

    public async Task<GetOriginalTextResponse> GetOriginalAsync(int bibleBookId, CancellationToken token = default)
    {
        var hebrew = bibleBookId <= LastHebrewBookId;
        var verseIds = await _repository.GetBookVerseIdsAsync(bibleBookId, token);
        var words = await _repository.GetBookOriginalWordsAsync(hebrew, bibleBookId, token);
        var links = await _repository.GetBookMappingRowsAsync(hebrew, bibleBookId, token);
        IReadOnlyList<int> partial = hebrew
            ? []
            : await _editions.GetPartialWordIdsAsync(words.Select(w => w.Id).ToList(), token);

        return new GetOriginalTextResponse
        {
            BibleBookId = bibleBookId,
            Text = "original",
            Language = hebrew ? "hebrew" : "greek",
            Verses = BuildOriginal(verseIds, words, links, partial.ToHashSet()),
        };
    }

    public async Task<GetOriginalTextResponse> GetLxxAsync(int bibleBookId, string form, CancellationToken token = default)
    {
        var rows = await _lxx.GetTextByHebRangeAsync(RevisionSql.HebRefId(bibleBookId, 0, 0), RevisionSql.HebRefId(bibleBookId, 999, 999), token);
        return new GetOriginalTextResponse
        {
            BibleBookId = bibleBookId,
            Text = "lxx",
            Language = "greek",
            Verses = BuildLxx(rows, form),
        };
    }

    /// <summary>Pure grouping (public for tests). <paramref name="words"/> are in reading order.</summary>
    public static List<OriginalTextVerseResponse> BuildOriginal(
        IReadOnlyList<int> verseIds,
        IReadOnlyList<ChapterOriginalWordRow> words,
        IReadOnlyList<BookMappingRow> links,
        IReadOnlySet<int> partialWordIds)
    {
        var wordsByVerse = words.ToLookup(w => w.HebRefId);
        var linksByVerse = links.ToLookup(l => l.HebRefId);
        return verseIds.Select(hebRefId =>
        {
            var verse = new OriginalTextVerseResponse { HebRefId = hebRefId, Links = [] };
            var indexOfWord = new Dictionary<int, int>();
            var partial = new List<int>();
            foreach (var word in wordsByVerse[hebRefId])
            {
                if (partialWordIds.Contains(word.Id))
                {
                    partial.Add(verse.Words.Count);
                }

                indexOfWord.TryAdd(word.Id, verse.Words.Count);
                verse.Ids.Add(word.Id);
                verse.Words.Add(word.Original);
            }

            // A link to a word of another verse is dropped, as in chapterOriginals.
            foreach (var link in linksByVerse[hebRefId])
            {
                if (indexOfWord.TryGetValue(link.StepWordId, out var index))
                {
                    verse.Links.Add([link.GermanPosition, index]);
                }
            }

            verse.Partial = partial.Count == 0 ? null : partial;
            return verse;
        }).ToList();
    }

    /// <summary>Pure grouping (public for tests).</summary>
    public static List<OriginalTextVerseResponse> BuildLxx(LxxChapterRows rows, string form)
    {
        var words = rows.Words.ToLookup(w => w.LxxVerseId);
        // Units without a text form (every book but Daniel) always stay. Key = the mapped verse, for additions the verse they follow.
        var units = rows.Units
            .Where(u => (u.TextForm.Length == 0 || u.TextForm == form) && (u.HebRefId ?? u.AfterHebRefId) is not null)
            .OrderBy(u => u.SortOrder)
            .ToLookup(u => (u.HebRefId ?? u.AfterHebRefId)!.Value);

        return rows.ElbHebRefIds.Order().Select(hebRefId =>
        {
            var verse = new OriginalTextVerseResponse { HebRefId = hebRefId };
            var firstTextOrder = units[hebRefId].FirstOrDefault(u => !IsAddition(u))?.SortOrder;
            var additions = new List<OriginalTextAdditionResponse>();
            foreach (var unit in units[hebRefId])
            {
                var unitWords = words[unit.Id].OrderBy(w => w.Position).ToList();
                if (!IsAddition(unit))
                {
                    verse.Ids.AddRange(unitWords.Select(w => w.Id));
                    verse.Words.AddRange(unitWords.Select(w => w.Greek));
                    continue;
                }

                additions.Add(new OriginalTextAdditionResponse
                {
                    Label = LxxChapterReadService.FormatRef(unit.BibleBookId, unit.Chapter, unit.Verse, unit.Subverse),
                    Ids = unitWords.Select(w => w.Id).ToList(),
                    Words = unitWords.Select(w => w.Greek).ToList(),
                    Before = unit.SortOrder < firstTextOrder ? true : null,
                });
            }

            verse.Additions = additions.Count == 0 ? null : additions;
            return verse;
        }).ToList();
    }

    private static bool IsAddition(LxxUnitRow unit) => unit.MapKind == "addition";
}
