namespace UnshackledWord.Domain.WebApi.ColorLayers;

/// <summary><c>GET api/colorLayers/{id}/chapter/{bibleBookId}/{chapter}?level=</c>.</summary>
public sealed class GetColorChapterRequest
{
    public int Id { get; set; }
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }

    /// <summary>Literalness level of the German text, as in <c>chapterWords</c>; 200 (default) = base level, 0 = Elb1871 only.</summary>
    public int Level { get; set; } = 200;
}

/// <summary>What to draw in one chapter for one layer.</summary>
public sealed class ColorChapterResponse
{
    public int LayerId { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>Only for the server: decides how the answer may be cached.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Hidden { get; set; }

    public List<ColorTagResponse> Tags { get; set; } = [];
}

public sealed class ColorTagResponse
{
    /// <summary>
    /// <c>s12</c> = reader tag 12 (<c>…/spans/12</c>), <c>b4</c> = rule 4 (<c>…/bulkTags/4</c>). A rule with keys and word classes may come twice, see
    /// <see cref="ByClass"/>. The rules come in the order of precedence: for one word and one kind of mark the first rule wins.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    public int StyleId { get; set; }

    /// <summary>Rules only: true for the words hit through a word class; they rank behind all words hit by their Strong's number.</summary>
    public bool? ByClass { get; set; }

    /// <summary>Ranges of German word positions, the positions of <c>chapterWords</c> at the same level.</summary>
    public List<ColorRangeResponse> German { get; set; } = [];

    /// <summary>Ranges of original word positions, the positions of <c>chapterOriginals</c>.</summary>
    public List<ColorRangeResponse> Original { get; set; } = [];

    /// <summary>Single words of positions that two words share, where only some of them are tagged.</summary>
    public List<ColorSharedWordResponse>? OriginalShared { get; set; }
}

public sealed class ColorRangeResponse
{
    public int Verse { get; set; }
    public int From { get; set; }
    public int To { get; set; }
}

public sealed class ColorSharedWordResponse
{
    public int Verse { get; set; }
    public int Position { get; set; }

    /// <summary>0 = the first word of the position, 1 = the second (order of <c>chapterOriginals</c>).</summary>
    public int Occurrence { get; set; }
}

/// <summary>The selected words of one verse: positions of <c>chapterWords</c> at the level of the request.</summary>
public sealed class ColorSpanVerse
{
    public int Verse { get; set; }
    public List<int> Positions { get; set; } = [];
}

/// <summary><c>POST api/colorLayers/{id}/spans</c>. Creator only. The server computes source words and corrections from the selection.</summary>
public sealed class CreateColorSpanRequest
{
    /// <summary>Route parameter: the layer.</summary>
    public int Id { get; set; }

    public int StyleId { get; set; }
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
    public int Level { get; set; } = 200;
    public List<ColorSpanVerse> Verses { get; set; } = [];
}

/// <summary><c>PUT api/colorLayers/{id}/spans/{spanId}</c>: another style and, with <see cref="Verses"/>, another selection. Creator only.</summary>
public sealed class UpdateColorSpanRequest
{
    public int Id { get; set; }
    public int SpanId { get; set; }
    public int StyleId { get; set; }

    /// <summary>Level of <see cref="Verses"/> and of the answer.</summary>
    public int Level { get; set; } = 200;

    /// <summary>The new selection in the chapter of the tag; omitted = the words stay.</summary>
    public List<ColorSpanVerse>? Verses { get; set; }
}

/// <summary><c>DELETE api/colorLayers/{id}/spans/{spanId}?level=</c>. Creator only.</summary>
public sealed class DeleteColorSpanRequest
{
    public int Id { get; set; }
    public int SpanId { get; set; }

    /// <summary>Query: level of the answered chapter.</summary>
    public int Level { get; set; } = 200;
}

/// <summary><c>GET api/colorLayers/{id}/spans?page=&amp;level=</c>: the reader tags of a layer, for everybody who may see it.</summary>
public sealed class ListColorSpansRequest
{
    public int Id { get; set; }
    public int Page { get; set; } = 1;

    /// <summary>Level of the German words, as in <c>chapterWords</c>.</summary>
    public int Level { get; set; } = 200;
}

public sealed class ColorSpanListResponse
{
    public const int ItemsPerPage = 50;

    public int LayerId { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>Number of reader tags of the layer.</summary>
    public int Total { get; set; }

    public int Page { get; set; }
    public int PageSize { get; set; }

    /// <summary>By book, chapter and first word.</summary>
    public List<ColorSpanItemResponse> Items { get; set; } = [];

    /// <summary>Tags of the whole layer with a word that no longer matches the text.</summary>
    public int StaleSpans { get; set; }

    /// <summary>Exceptions of the layer's rules whose word no longer matches.</summary>
    public int StaleExceptions { get; set; }

    /// <summary>The stale tags, then the stale exceptions.</summary>
    public List<ColorStaleResponse> Stale { get; set; } = [];
}

public sealed class ColorSpanItemResponse
{
    public int SpanId { get; set; }
    public int StyleId { get; set; }
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }

    /// <summary>The German words the tag colours, as in the chapter answer; empty when none match any more.</summary>
    public List<ColorRangeResponse> German { get; set; } = [];

    public string Text { get; set; } = string.Empty;

    /// <summary>A word of the tag no longer matches the text and is not applied.</summary>
    public bool Stale { get; set; }
}

/// <summary>Either a reader tag (<see cref="SpanId"/>) or an exception of a rule (<see cref="BulkTagId"/>).</summary>
public sealed class ColorStaleResponse
{
    public int? SpanId { get; set; }
    public int? BulkTagId { get; set; }
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
    public int? Verse { get; set; }
}
