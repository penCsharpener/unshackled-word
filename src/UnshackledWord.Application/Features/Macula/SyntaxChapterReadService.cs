using UnshackledWord.Application.Features.Revision;
using UnshackledWord.Domain.WebApi.Syntax;

namespace UnshackledWord.Application.Features.Macula;

public interface ISyntaxChapterReadService
{
    /// <summary>Null when the book is not one of the 66 books of the Old and New Testament.</summary>
    Task<GetSyntaxChapterResponse?> GetChapterAsync(int bibleBookId, int chapter, CancellationToken token = default);
}

/// <summary>The MACULA syntax of one Elberfelder chapter (roadmap 0033.5).</summary>
public sealed class SyntaxChapterReadService : ISyntaxChapterReadService
{
    public const int LastHebrewBookId = 39;
    public const int LastBookId = 66;

    private readonly ISyntaxChapterRepository _repository;

    public SyntaxChapterReadService(ISyntaxChapterRepository repository)
    {
        _repository = repository;
    }

    public async Task<GetSyntaxChapterResponse?> GetChapterAsync(int bibleBookId, int chapter, CancellationToken token = default)
    {
        if (bibleBookId is < 1 or > LastBookId)
        {
            return null;
        }

        var hebrew = bibleBookId <= LastHebrewBookId;
        var (from, to) = RevisionSql.ChapterRange(bibleBookId, chapter);
        var rows = await _repository.GetChapterAsync(hebrew, from, to, token);
        return SyntaxChapterMapper.Build(bibleBookId, chapter, hebrew, rows);
    }
}
