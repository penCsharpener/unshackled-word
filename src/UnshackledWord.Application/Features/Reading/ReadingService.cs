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
        var prefix = Prefix(request.Language);
        var result = await _repository.MarkAsync(userId, request.PassId, [.. request.Verses.Select(v => chapterBase + v)], request.Read == true, prefix, token);

        return (result.Status, new MarkChapterReadingResponse { PassId = result.PassId, Changed = ToVerses(result.ChangedHebRefIds) });
    }

    public async Task<(ReadingStatus Status, MarkBookReadingResponse Response)> MarkBookAsync(int userId, MarkBookReadingRequest request, CancellationToken token = default)
    {
        var from = ChapterBase(request.BookId, request.Chapter ?? 0);
        var to = request.Chapter is null ? ChapterBase(request.BookId + 1, 0) - 1 : from + LastVerseSlot;
        var prefix = Prefix(request.Language);
        var result = await _repository.MarkRangeAsync(userId, request.PassId, from, to, request.Read == true, prefix, token);

        return (result.Status, new MarkBookReadingResponse { PassId = result.PassId, Changed = result.ChangedHebRefIds.Count() });
    }

    public async Task<ListReadingPassesResponse> ListPassesAsync(int userId, CancellationToken token = default) =>
        new() { Passes = [.. (await _repository.ListPassesAsync(userId, token)).Select(ToResponse)] };

    public async Task<ReadingOverviewResponse?> GetOverviewAsync(int userId, int passId, CancellationToken token = default)
    {
        var overview = await _repository.GetOverviewAsync(userId, passId, token);
        if (overview is null)
        {
            return null;
        }

        return new ReadingOverviewResponse
        {
            PassId = overview.Pass.Id,
            Name = overview.Pass.Name,
            Read = overview.Pass.ReadVerses,
            Total = overview.Pass.TotalVerses,
            LastChapter = overview.LastHebRefId is { } last ? new ReadingChapterRef { BookId = last / 1_000_000, Chapter = last / 1000 % 1000 } : null,
            Books =
            [
                .. overview.Chapters.GroupBy(c => c.BookId).Select(book => new ReadingBookProgress
                {
                    BookId = book.Key,
                    Read = book.Sum(c => c.Read),
                    Total = book.Sum(c => c.Total),
                    Chapters = [.. book.OrderBy(c => c.Chapter).Select(c => new ReadingChapterProgress { Chapter = c.Chapter, FirstVerse = c.FirstVerse == 1 ? null : c.FirstVerse, Read = c.Read, Total = c.Total })],
                }).OrderBy(b => b.BookId),
            ],
        };
    }

    public async Task<ReadingPassResponse> CreatePassAsync(int userId, CreateReadingPassRequest request, CancellationToken token = default) =>
        ToResponse(await _repository.CreatePassAsync(userId, request.Name.Trim(), token));

    public async Task<ReadingPassResponse?> UpdatePassAsync(int userId, UpdateReadingPassRequest request, CancellationToken token = default)
    {
        var pass = await _repository.UpdatePassAsync(userId, request.Id, new ReadingPassChange(request.Name?.Trim(), request.Active, request.Finished), token);

        return pass is null ? null : ToResponse(pass);
    }

    public Task<bool> DeletePassAsync(int userId, int passId, CancellationToken token = default) => _repository.DeletePassAsync(userId, passId, token);

    private static ReadingPassResponse ToResponse(ReadingPass p) => new()
    {
        Id = p.Id,
        Name = p.Name,
        IsActive = p.IsActive,
        StartedAt = p.StartedAt,
        FinishedAt = p.FinishedAt,
        ReadVerses = p.ReadVerses,
        TotalVerses = p.TotalVerses,
    };

    private static string Prefix(string? language) => language == "en" ? "Read-through" : "Durchgang";

    private static int ChapterBase(int bookId, int chapter) => bookId * 1_000_000 + chapter * 1_000;

    private static int[] ToVerses(IEnumerable<int> hebRefIds) => [.. hebRefIds.Select(id => id % 1_000).Order()];
}
