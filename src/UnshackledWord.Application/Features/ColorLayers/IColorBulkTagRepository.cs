namespace UnshackledWord.Application.Features.ColorLayers;

/// <summary>One rule as stored, with its keys and exceptions.</summary>
public sealed class ColorBulkTagRecord
{
    public int Id { get; set; }
    public int StyleId { get; set; }
    public int SortOrder { get; set; }
    public string[] WordClasses { get; set; } = [];
    public List<string> Keys { get; set; } = [];
    public List<string> ExcludedKeys { get; set; } = [];
    public List<ColorExceptionRow> Exceptions { get; set; } = [];

    public List<int> GroupIds { get; set; } = [];

    /// <summary>The numbers of the groups, as they are now.</summary>
    public List<string> GroupKeys { get; set; } = [];

    public ColorRuleDefinition Definition => new(Keys.Union(GroupKeys).ToList(), ExcludedKeys, WordClasses);
}

/// <summary>An occurrence a rule leaves out; not applied when the hash no longer matches.</summary>
public sealed class ColorExceptionRow
{
    public int BulkTagId { get; set; }
    public int LxxRefId { get; set; }
    public int Position { get; set; }
    public short Occurrence { get; set; }
    public string WordHash { get; set; } = string.Empty;
}

/// <summary>What a write of a rule sets; <see cref="SortOrder"/> null = at the end (new) or unchanged.</summary>
public sealed record ColorBulkTagValues(int StyleId, int? SortOrder, IReadOnlyList<string> WordClasses, IReadOnlyList<string> Keys,
    IReadOnlyList<string> ExcludedKeys, IReadOnlyList<int> GroupIds);

/// <summary>A STEP word with what a rule needs. <see cref="Strongs"/> is the unparsed column, see <see cref="ColorRuleMatcher.Roots"/>.</summary>
public sealed class ColorSourceWordRow
{
    public int StepWordId { get; set; }

    /// <summary>The verse as in the reader.</summary>
    public int HebRefId { get; set; }

    public int LxxRefId { get; set; }
    public int Position { get; set; }
    public short Occurrence { get; set; }
    public string Text { get; set; } = string.Empty;
    public string? Strongs { get; set; }
    public string? Grammar { get; set; }
}

/// <summary>Which words of a testament to load: regular expressions on the Strong's column and the grammar code; the matcher decides afterwards.</summary>
public sealed record ColorSourceFilter(string? StrongsPattern, string? GrammarPattern);

/// <summary>A link of a German word of the unrevised Elb1871 to a STEP word, added words left out.</summary>
public sealed class ColorGermanLinkRow
{
    public int HebRefId { get; set; }
    public int Position { get; set; }
    public int StepWordId { get; set; }

    /// <summary>The STEP word stands in the verse of the German word.</summary>
    public bool OwnVerse { get; set; }

    public string? Stts { get; set; }
}

public sealed class ColorGermanTextRow
{
    public int HebRefId { get; set; }
    public int Position { get; set; }
    public string Text { get; set; } = string.Empty;
    public string? Stts { get; set; }
}

/// <summary>Rules (bulk tags) of the colour layers and the words they are resolved on (roadmap 0044.8).</summary>
public interface IColorBulkTagRepository
{
    /// <summary>The numbers of each of these groups that exists.</summary>
    Task<IReadOnlyDictionary<int, List<string>>> GetGroupKeysAsync(IReadOnlyCollection<int> groupIds, CancellationToken token = default);

    /// <summary>The rules of a layer by <c>SortOrder</c>.</summary>
    Task<IReadOnlyList<ColorBulkTagRecord>> ListAsync(int layerId, CancellationToken token = default);

    Task<ColorWriteResult> CreateAsync(int userId, int layerId, ColorBulkTagValues tag, IReadOnlyList<ColorExceptionRow> exceptions,
        CancellationToken token = default);

    Task<ColorWriteResult> UpdateAsync(int userId, int layerId, int tagId, ColorBulkTagValues tag, CancellationToken token = default);

    Task<ColorWriteResult> DeleteAsync(int userId, int layerId, int tagId, CancellationToken token = default);

    Task<ColorWriteResult> AddExceptionAsync(int userId, int layerId, int tagId, ColorExceptionRow exception, CancellationToken token = default);

    Task<ColorWriteResult> RemoveExceptionAsync(int userId, int layerId, int tagId, int lxxRefId, int position, int occurrence,
        CancellationToken token = default);

    Task<IReadOnlyList<ColorSourceWordRow>> GetSourceWordsByIdAsync(bool hebrew, IReadOnlyCollection<int> stepWordIds, CancellationToken token = default);

    /// <summary>All STEP words of the given verses (<c>HebRefId</c> not set).</summary>
    Task<IReadOnlyList<ColorSourceWordRow>> GetSourceWordsOfVersesAsync(bool hebrew, IReadOnlyCollection<int> lxxRefIds, CancellationToken token = default);

    /// <summary>Candidates of one testament over the whole Bible, in text order.</summary>
    Task<IReadOnlyList<ColorSourceWordRow>> FindSourceWordsAsync(bool hebrew, ColorSourceFilter filter, CancellationToken token = default);

    /// <summary>All links of the German words that have a link to one of the STEP words.</summary>
    Task<IReadOnlyList<ColorGermanLinkRow>> GetGermanLinksAsync(bool hebrew, IReadOnlyCollection<int> stepWordIds, CancellationToken token = default);

    Task<IReadOnlyList<ColorGermanTextRow>> GetGermanWordsAsync(IReadOnlyCollection<int> hebRefIds, CancellationToken token = default);

    /// <summary>The morphology tags of the verses in the range; <c>Text</c> is not set.</summary>
    Task<IReadOnlyList<ColorGermanTextRow>> GetMorphologyAsync(int fromHebRefId, int toHebRefId, CancellationToken token = default);
}
