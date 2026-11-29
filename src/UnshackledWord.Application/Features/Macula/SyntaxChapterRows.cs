namespace UnshackledWord.Application.Features.Macula;

/// <summary>A MACULA token that lines up with a STEP word of the chapter (roadmap 0033.5). <see cref="LxxRefId"/> is the Elberfelder verse (BBCCCVVV) of the STEP word.</summary>
public sealed class SyntaxTokenRow
{
    public int StepWordId { get; set; }
    public int LxxRefId { get; set; }
    public int Position { get; set; }
    public string TokenId { get; set; } = string.Empty;

    /// <summary>Hebrew morpheme number within the word; null for Greek.</summary>
    public int? MorphemeNo { get; set; }

    public string? HeadId { get; set; }
    public string Relation { get; set; } = string.Empty;
    public bool HeadElided { get; set; }
    public string[]? ReferentIds { get; set; }
    public string[]? SubjectRefIds { get; set; }
}

/// <summary>
/// A token named as head, referent or subject by a token of the chapter, with its STEP word when it lines up with one. <see cref="StepRefId"/> and
/// <see cref="StepText"/> belong to that STEP word (Elberfelder counting); chapter, verse and text are MACULA's own.
/// </summary>
public sealed class SyntaxTargetRow
{
    public string TokenId { get; set; } = string.Empty;
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
    public int Verse { get; set; }
    public string Text { get; set; } = string.Empty;
    public int? StepWordId { get; set; }
    public int? StepRefId { get; set; }
    public string? StepText { get; set; }
}

public sealed class SyntaxChapterRows
{
    public IReadOnlyList<SyntaxTokenRow> Tokens { get; init; } = [];
    public IReadOnlyList<SyntaxTargetRow> Targets { get; init; } = [];
}

/// <summary>Reads of <c>MaculaGreekTokens</c>/<c>MaculaHebrewTokens</c> for the reader (roadmap 0033.5).</summary>
public interface ISyntaxChapterRepository
{
    /// <summary>
    /// The tokens of the STEP words whose Elberfelder verse (<c>LxxRefId</c>) lies in the range, plus every token they point to (head, referents, subjects)
    /// in one further query. An empty token table gives empty lists.
    /// </summary>
    Task<SyntaxChapterRows> GetChapterAsync(bool hebrew, int fromHebRefId, int toHebRefId, CancellationToken token = default);
}
