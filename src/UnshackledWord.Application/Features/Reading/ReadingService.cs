using UnshackledWord.Domain.WebApi.Reading;

namespace UnshackledWord.Application.Features.Reading;

/// <summary>Verse numbers of the API to verse ids (BBCCCVVV) and back (roadmap 0038.1).</summary>
public sealed class ReadingService
{
    private const int LastVerseSlot = 999;

    private readonly IReadingRepository _repository;

    public ReadingService(IReadingRepository repository)
    {
        _repository = repository;
    }

    public async Task<ChapterReadingResponse?> GetChapterAsync(int userId, GetChapterReadingRequest request, CancellationToken token = default)
    {
        var first = ChapterBase(request.BookId, request.Chapter);
        var chapter = await _repository.GetChapterAsync(userId, request.PassId, first, first + LastVerseSlot, token);

        return chapter is null
            ? null
            : new ChapterReadingResponse { PassId = chapter.PassId, PassName = chapter.PassName, Verses = ToVerses(chapter.HebRefIds) };
    }

    public async Task<(ReadingStatus Status, MarkChapterReadingResponse Response)> MarkAsync(int userId, MarkChapterReadingRequest request, CancellationToken token = default)
    {
        var chapterBase = ChapterBase(request.BookId, request.Chapter);
        var prefix = request.Language == "en" ? "Read-through" : "Durchgang";
        var result = await _repository.MarkAsync(userId, request.PassId, [.. request.Verses.Select(v => chapterBase + v)], request.Read == true, prefix, token);

        return (result.Status, new MarkChapterReadingResponse { PassId = result.PassId, Changed = ToVerses(result.ChangedHebRefIds) });
    }

    private static int ChapterBase(int bookId, int chapter) => bookId * 1_000_000 + chapter * 1_000;

    private static int[] ToVerses(IEnumerable<int> hebRefIds) => [.. hebRefIds.Select(id => id % 1_000).Order()];
}
