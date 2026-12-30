namespace UnshackledWord.Domain.WebApi.ColorLayers;

/// <summary>The word classes a rule can name (roadmap 0044.8). Same list as the check constraint of <c>ColorBulkTags</c>.</summary>
public static class ColorWordClasses
{
    public const string Person = "person";
    public const string Place = "place";
    public const string People = "people";
    public const string Cardinal = "cardinal";
    public const string Ordinal = "ordinal";

    public static readonly string[] All = [Person, Place, People, Cardinal, Ordinal];
}

/// <summary>One occurrence in the original: a STEP word, addressed as in the tags.</summary>
public sealed class ColorOccurrenceDto
{
    public int LxxRefId { get; set; }

    /// <summary>PositionInVerse of the STEP word.</summary>
    public int Position { get; set; }

    /// <summary>0, or the place among the STEP words sharing reference and position.</summary>
    public int Occurrence { get; set; }
}

/// <summary>One rule (bulk tag) of a layer.</summary>
public sealed class ColorBulkTagDto
{
    public int Id { get; set; }
    public int StyleId { get; set; }
    public int SortOrder { get; set; }
    public List<string> WordClasses { get; set; } = [];

    /// <summary>Strong's keys, <c>H4397H</c>, or <c>H4397</c> for all letters.</summary>
    public List<string> Keys { get; set; } = [];

    /// <summary>Strong's keys the rule never hits, also within a word class.</summary>
    public List<string> ExcludedKeys { get; set; } = [];

    /// <summary>Word groups the rule names.</summary>
    public List<int> GroupIds { get; set; } = [];

    /// <summary>Source words of the whole Bible the rule hits, without the exceptions.</summary>
    public int HitCount { get; set; }

    public int ExceptionCount { get; set; }
}

/// <summary>What a rule names.</summary>
public abstract class ColorRuleTargets
{
    public List<string> WordClasses { get; set; } = [];
    public List<string> Keys { get; set; } = [];
    public List<string> ExcludedKeys { get; set; } = [];

    /// <summary>Word groups (roadmap 0045) whose numbers count as keys of the rule.</summary>
    public List<int> GroupIds { get; set; } = [];
}

public abstract class SaveColorBulkTagRequest : ColorRuleTargets
{
    /// <summary>Route parameter: the layer.</summary>
    public int Id { get; set; }

    public int StyleId { get; set; }

    /// <summary>Order among the rules. Omitted: at the end for a new rule, unchanged for an existing one.</summary>
    public int? SortOrder { get; set; }
}

/// <summary><c>POST api/colorLayers/{id}/bulkTags</c>. Creator only.</summary>
public sealed class CreateColorBulkTagRequest : SaveColorBulkTagRequest
{
    public List<ColorOccurrenceDto> Exceptions { get; set; } = [];
}

/// <summary><c>PUT api/colorLayers/{id}/bulkTags/{tagId}</c>: replaces style and targets, the exceptions stay. Creator only.</summary>
public sealed class UpdateColorBulkTagRequest : SaveColorBulkTagRequest
{
    public int TagId { get; set; }
}

/// <summary><c>DELETE api/colorLayers/{id}/bulkTags/{tagId}</c>. Creator only.</summary>
public sealed class DeleteColorBulkTagRequest
{
    public int Id { get; set; }
    public int TagId { get; set; }
}

/// <summary><c>PUT</c>/<c>DELETE api/colorLayers/{id}/bulkTags/{tagId}/exceptions</c>: one occurrence. Creator only.</summary>
public sealed class ColorBulkTagExceptionRequest
{
    public int Id { get; set; }
    public int TagId { get; set; }
    public int LxxRefId { get; set; }
    public int Position { get; set; }
    public int Occurrence { get; set; }
}

/// <summary><c>GET api/colorLayers/{id}/bulkTags/{tagId}/word</c>: which occurrences of a rule colour one shown German word.</summary>
public sealed class GetColorRuleWordRequest
{
    public int Id { get; set; }
    public int TagId { get; set; }
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
    public int Verse { get; set; }
    /// <summary>Position of the shown word at <see cref="Level"/>.</summary>
    public int Position { get; set; }
    public int Level { get; set; }
}

public sealed class ColorOccurrenceResponse
{
    public int LxxRefId { get; set; }
    public int Position { get; set; }
    public int Occurrence { get; set; }
}

public sealed class ColorRuleWordResponse
{
    public List<ColorOccurrenceResponse> Occurrences { get; set; } = [];
}

/// <summary><c>POST api/colorLayers/bulkTags/preview</c>: what a rule hits, saved or not.</summary>
public sealed class PreviewColorBulkTagRequest : ColorRuleTargets
{
    /// <summary>With <see cref="BulkTagId"/>: the stored exceptions of that saved rule apply too.</summary>
    public int? LayerId { get; set; }

    public int? BulkTagId { get; set; }

    /// <summary>Exceptions chosen in the form and not saved yet.</summary>
    public List<ColorOccurrenceDto> Exceptions { get; set; } = [];

    /// <summary>Only the occurrences of this book; the counts stay those of the whole Bible.</summary>
    public int? Book { get; set; }

    /// <summary>1 based.</summary>
    public int Page { get; set; } = 1;

    public bool OnlyExceptions { get; set; }
}

public sealed class ColorBulkTagPreviewResponse
{
    public ColorHitCountDto OldTestament { get; set; } = new();
    public ColorHitCountDto NewTestament { get; set; } = new();

    /// <summary>Counts per Strong's number of the hit words.</summary>
    public List<ColorKeyCountDto> Keys { get; set; } = [];

    public int Page { get; set; }
    public int PageSize { get; set; }

    /// <summary>Occurrences that the paging runs over (book and <c>onlyExceptions</c> applied).</summary>
    public int Total { get; set; }

    public List<ColorHitDto> Occurrences { get; set; } = [];
}

public sealed class ColorHitCountDto
{
    public int SourceWords { get; set; }
    public int GermanWords { get; set; }
}

public sealed class ColorKeyCountDto
{
    public string Strongs { get; set; } = string.Empty;
    public int SourceWords { get; set; }
    public int GermanWords { get; set; }
}

/// <summary>One hit occurrence with its verse in the Elb1871.</summary>
public sealed class ColorHitDto
{
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
    public int Verse { get; set; }
    public int LxxRefId { get; set; }
    public int Position { get; set; }
    public int Occurrence { get; set; }
    public string Strongs { get; set; } = string.Empty;
    public string Original { get; set; } = string.Empty;

    /// <summary>Left out by an exception.</summary>
    public bool Excluded { get; set; }

    public List<ColorVerseWordDto> Words { get; set; } = [];

    /// <summary>Positions of <see cref="Words"/> the rule colours.</summary>
    public List<int> Hits { get; set; } = [];
}

public sealed class ColorVerseWordDto
{
    public int Position { get; set; }
    public string Text { get; set; } = string.Empty;
}
