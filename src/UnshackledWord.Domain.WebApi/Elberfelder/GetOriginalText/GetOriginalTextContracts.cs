namespace UnshackledWord.Domain.WebApi.Elberfelder.GetOriginalText;

public sealed record GetOriginalTextRequest
{
    public int BibleBookId { get; set; }

    /// <summary>"original" (Hebrew or Greek, the default) or "lxx" (books 1-39).</summary>
    public string? Text { get; set; }

    /// <summary>Text form of Daniel in the LXX: "th" (default) or "og"; ignored elsewhere.</summary>
    public string? Form { get; set; }
}

public sealed class GetOriginalTextResponse
{
    public int BibleBookId { get; set; }

    /// <summary>"original" or "lxx".</summary>
    public string Text { get; set; } = "";

    /// <summary>"hebrew" or "greek".</summary>
    public string Language { get; set; } = "";

    /// <summary>Every Elb1871 verse of the book in <c>HebRefId</c> order.</summary>
    public List<OriginalTextVerseResponse> Verses { get; set; } = [];
}

public sealed class OriginalTextVerseResponse
{
    public int HebRefId { get; set; }

    /// <summary>Word ids (<c>StepHebrewWords</c>, <c>StepGreekWords</c> or <c>LxxWords</c>), parallel to <see cref="Words"/>.</summary>
    public List<int> Ids { get; set; } = [];

    public List<string> Words { get; set; } = [];

    /// <summary>Indexes into <see cref="Words"/> of Greek words not in all main editions.</summary>
    public List<int>? Partial { get; set; }

    /// <summary>Pairs [German <c>PositionInVerse</c>, index into <see cref="Words"/>]; null for the LXX, which has none.</summary>
    public List<int[]>? Links { get; set; }

    /// <summary>LXX additions that stand with this verse.</summary>
    public List<OriginalTextAdditionResponse>? Additions { get; set; }
}

public sealed class OriginalTextAdditionResponse
{
    /// <summary>Rahlfs reference, e.g. <c>Est.1:1.1</c>.</summary>
    public string Label { get; set; } = "";

    public List<int> Ids { get; set; } = [];
    public List<string> Words { get; set; } = [];

    /// <summary>True when the addition stands before the verse (Esther addition A); null = after it.</summary>
    public bool? Before { get; set; }
}
