namespace UnshackledWord.Domain.WebApi.Elberfelder.GetBookText;

public sealed record GetBookTextRequest
{
    public int BibleBookId { get; set; }

    /// <summary>Literalness level 1-1000; 200 (default) = base level, 0 = Elb1871 only.</summary>
    public int Level { get; set; } = 200;
}

/// <summary>The text of one whole Bible book, compact enough to lay out the book view (roadmap 0040).</summary>
public sealed class GetBookTextResponse
{
    public int BibleBookId { get; set; }
    public List<BookTextVerseResponse> Verses { get; set; } = [];
}

public sealed class BookTextVerseResponse
{
    public int HebRefId { get; set; }
    public int Chapter { get; set; }
    public int Verse { get; set; }

    /// <summary>The display tokens of the reader, in order (those of <c>chapterWords</c>).</summary>
    public List<string> Words { get; set; } = [];

    /// <summary>
    /// Verses showing a revision variant only (omitted otherwise): per word, at the same index, the Elb1871 <c>PositionInVerse</c>
    /// it is based on; null for a variant-only word.
    /// </summary>
    public List<int?>? BasePositions { get; set; }
}
