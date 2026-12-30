using System.Globalization;
using System.Text.RegularExpressions;
using FluentValidation;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Application.Features.Revision;
using UnshackledWord.Domain.Models.BibleStructure;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Infrastructure.Seed.ColorLayers;

/// <summary>A source word in a file: the address of a STEP word and the hash of its text.</summary>
public sealed record ColorSeedWord(int LxxRefId, int Position, short Occurrence, string WordHash)
{
    public (int LxxRefId, int Position, short Occurrence) Key => (LxxRefId, Position, Occurrence);

    public override string ToString() => FormattableString.Invariant($"{LxxRefId}.{Position}.{Occurrence}.{WordHash}");
}

/// <summary>A correction in a file: a word of the unrevised Elb1871 that is added (<c>+</c>) or left out (<c>-</c>).</summary>
public sealed record ColorSeedGerman(bool Added, int HebRefId, int Position, string WordHash)
{
    public (int HebRefId, int Position) Key => (HebRefId, Position);

    public override string ToString() => FormattableString.Invariant($"{(Added ? '+' : '-')}{HebRefId}.{Position}.{WordHash}");
}

/// <summary>The files of the colour layers (roadmap 0044.11) and of the word groups (0045.5).</summary>
public sealed record ColorLayerSeedData(
    IReadOnlyList<ColorLayerSeedLine> Layers,
    IReadOnlyList<ColorStyleSeedLine> Styles,
    IReadOnlyList<ColorSpanSeedLine> Spans,
    IReadOnlyList<ColorBulkTagSeedLine> BulkTags)
{
    public IReadOnlyList<ColorGroupSeedLine> Groups { get; init; } = [];
}

/// <summary>Format and checks of the files of the colour layers, pure.</summary>
public static partial class ColorLayerSeedFiles
{
    private const int MaxProblems = 20;

    private static readonly UpdateColorLayerRequestValidator LayerRules = new();
    private static readonly SaveColorStyleRequestValidator StyleRules = new();
    private static readonly ColorRuleTargetsValidator TargetRules = new();
    private static readonly SaveColorGroupRequestValidator GroupRules = new();

    public static (byte[] Bytes, string Sha256) Serialize(IEnumerable<ColorLayerSeedLine> lines) => SeedCsv.Serialize<ColorLayerSeedLine, ColorLayerSeedLineMap>(lines);

    public static (byte[] Bytes, string Sha256) Serialize(IEnumerable<ColorStyleSeedLine> lines) => SeedCsv.Serialize<ColorStyleSeedLine, ColorStyleSeedLineMap>(lines);

    public static (byte[] Bytes, string Sha256) Serialize(IEnumerable<ColorSpanSeedLine> lines) => SeedCsv.Serialize<ColorSpanSeedLine, ColorSpanSeedLineMap>(lines);

    public static (byte[] Bytes, string Sha256) Serialize(IEnumerable<ColorBulkTagSeedLine> lines) =>
        SeedCsv.Serialize<ColorBulkTagSeedLine, ColorBulkTagSeedLineMap>(lines);

    public static (byte[] Bytes, string Sha256) Serialize(IEnumerable<ColorGroupSeedLine> lines) =>
        SeedCsv.Serialize<ColorGroupSeedLine, ColorGroupSeedLineMap>(lines);

    public static ColorLayerSeedData Parse(byte[] layers, byte[] styles, byte[] spans, byte[] bulkTags, byte[]? groups = null)
    {
        var data = new ColorLayerSeedData(
            SeedCsv.Read<ColorLayerSeedLine, ColorLayerSeedLineMap>(layers),
            SeedCsv.Read<ColorStyleSeedLine, ColorStyleSeedLineMap>(styles),
            SeedCsv.Read<ColorSpanSeedLine, ColorSpanSeedLineMap>(spans),
            SeedCsv.Read<ColorBulkTagSeedLine, ColorBulkTagSeedLineMap>(bulkTags))
        {
            Groups = groups is null ? [] : SeedCsv.Read<ColorGroupSeedLine, ColorGroupSeedLineMap>(groups),
        };

        foreach (var group in data.Groups)
        {
            group.Description = group.Description.ReplaceLineEndings("\n");
        }

        foreach (var layer in data.Layers)
        {
            // a checkout may turn the files into CRLF
            layer.Description = layer.Description.ReplaceLineEndings("\n");
        }

        foreach (var style in data.Styles)
        {
            style.Background = Color(style.Background);
            style.Brackets = Color(style.Brackets);
            style.Quotes = Color(style.Quotes);
            style.Underline = Color(style.Underline);
            style.DottedUnderline = Color(style.DottedUnderline);
            style.Box = Color(style.Box);
            style.Circle = Color(style.Circle);
            style.MarginLine = Color(style.MarginLine);
        }

        return data;

        static string? Color(string? value) => string.IsNullOrEmpty(value) ? null : value;
    }

    public static string[] List(string field) => field.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Null when the field is not a list of word addresses; an empty field is an empty list.</summary>
    public static List<ColorSeedWord>? ParseWords(string field)
    {
        var words = new List<ColorSeedWord>();
        foreach (var token in List(field))
        {
            var parts = token.Split('.');
            if (parts.Length != 4 || !Number(parts[0], out var refId) || !Number(parts[1], out var position)
                || !short.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var occurrence)
                || refId is < 1_000_000 or >= 67_000_000 || !HashPattern().IsMatch(parts[3]))
            {
                return null;
            }

            words.Add(new ColorSeedWord(refId, position, occurrence, parts[3]));
        }

        return words;
    }

    /// <summary>Null when the field is not a list of corrections; an empty field is an empty list.</summary>
    public static List<ColorSeedGerman>? ParseGerman(string field)
    {
        var words = new List<ColorSeedGerman>();
        foreach (var token in List(field))
        {
            var parts = token[1..].Split('.');
            if (token[0] is not ('+' or '-') || parts.Length != 3 || !Number(parts[0], out var refId) || !Number(parts[1], out var position)
                || !HashPattern().IsMatch(parts[2]))
            {
                return null;
            }

            words.Add(new ColorSeedGerman(token[0] == '+', refId, position, parts[2]));
        }

        return words;
    }

    private static bool Number(string text, out int value) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    /// <summary>
    /// Throws with every problem (at most <see cref="MaxProblems"/> named), so that nothing is written from a broken file. Names, marks, classes and keys follow
    /// the same rules as in the editor.
    /// </summary>
    public static void Validate(ColorLayerSeedData data)
    {
        var problems = new List<string>();

        void Check<T>(string file, int line, AbstractValidator<T> rules, T value) =>
            problems.AddRange(rules.Validate(value).Errors.Select(e => $"{file} line {line}: {e.ErrorMessage}"));

        var layers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (line, number) in Numbered(data.Layers))
        {
            Check("layers.csv", number, LayerRules, new UpdateColorLayerRequest { Name = line.Name, Description = line.Description });
            if (!Guid.TryParseExact(line.SeedKey, "D", out var key) || key.ToString("D") != line.SeedKey)
            {
                problems.Add($"layers.csv line {number}: the seed key is no lower-case UUID");
            }
            else if (!layers.Add(line.SeedKey))
            {
                problems.Add($"layers.csv line {number}: {line.SeedKey} twice");
            }
        }

        foreach (var (line, number) in Numbered(data.Styles))
        {
            Check("styles.csv", number, StyleRules, new CreateColorStyleRequest
            {
                Name = line.Name, Background = line.Background, Brackets = line.Brackets, Quotes = line.Quotes, QuotesDouble = line.QuotesDouble,
                Underline = line.Underline, DottedUnderline = line.DottedUnderline, Box = line.Box, Circle = line.Circle, MarginLine = line.MarginLine,
                Bold = line.Bold, Italic = line.Italic,
            });
            if (!layers.Contains(line.Layer))
            {
                problems.Add($"styles.csv line {number}: unknown layer '{line.Layer}'");
            }
        }

        var styles = data.Styles.Select(s => (s.Layer, s.Style)).ToHashSet();
        foreach (var layer in data.Styles.GroupBy(s => s.Layer))
        {
            if (!layer.Select(s => s.Style).Order().SequenceEqual(Enumerable.Range(1, layer.Count())))
            {
                problems.Add($"styles.csv: the styles of layer {layer.Key} are not numbered 1 to {layer.Count()}");
            }
        }

        foreach (var (line, number) in Numbered(data.Spans))
        {
            var words = ParseWords(line.Words);
            var german = ParseGerman(line.German);
            var known = BibleBook.AllBooks.TryGetValue(line.Book, out var book) && line.Chapter >= 1 && line.Chapter <= book.VersesPerChapterHeb.Length;
            if (!styles.Contains((line.Layer, line.Style)))
            {
                problems.Add($"spans.csv line {number}: unknown style");
            }

            if (!known || words is not { Count: > 0 } || !Unique(words.Select(w => w.Key)) || german is null || !Unique(german.Select(g => g.Key))
                || words.Any(w => w.LxxRefId < 40_000_000 != RevisionSql.IsHebrew(line.Book))
                || german.Any(g => g.HebRefId / 1000 != line.Book * 1000 + line.Chapter))
            {
                problems.Add($"spans.csv line {number}: invalid value");
            }
        }

        var groups = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (line, number) in Numbered(data.Groups))
        {
            var keys = List(line.Keys);
            Check("groups.csv", number, GroupRules, new SaveColorGroupRequest { Name = line.Name, Description = line.Description, Keys = [.. keys] });
            if (!Guid.TryParseExact(line.SeedKey, "D", out var key) || key.ToString("D") != line.SeedKey || !groups.Add(line.SeedKey))
            {
                problems.Add($"groups.csv line {number}: the seed key is no lower-case UUID or occurs twice");
            }

            if (!Unique(keys) || keys.Any(k => ColorRuleMatcher.NormalizeKey(k) != k))
            {
                problems.Add($"groups.csv line {number}: invalid value");
            }
        }

        foreach (var (line, number) in Numbered(data.BulkTags))
        {
            var exceptions = ParseWords(line.Exceptions);
            var targets = new CreateColorBulkTagRequest
            {
                WordClasses = [.. List(line.Classes)], Keys = [.. List(line.Keys)], ExcludedKeys = [.. List(line.ExcludedKeys)],
                // only how many there are counts here
                GroupIds = [.. List(line.Groups).Select((_, i) => i)],
            };
            if (!Unique(List(line.Groups)) || !List(line.Groups).All(groups.Contains))
            {
                problems.Add($"bulk-tags.csv line {number}: unknown word group");
            }
            Check("bulk-tags.csv", number, TargetRules, targets);
            if (!styles.Contains((line.Layer, line.Style)))
            {
                problems.Add($"bulk-tags.csv line {number}: unknown style");
            }

            var keys = targets.Keys.Concat(targets.ExcludedKeys).ToList();
            if (!Unique(keys) || !Unique(targets.WordClasses) || keys.Any(k => ColorRuleMatcher.NormalizeKey(k) != k)
                || exceptions is null || !Unique(exceptions.Select(w => w.Key)))
            {
                problems.Add($"bulk-tags.csv line {number}: invalid value");
            }
        }

        Limit(data.Styles.Select(s => s.Layer), ColorLayerLimits.StylesPerLayer, "styles.csv");
        Limit(data.Spans.Select(s => s.Layer), ColorLayerLimits.SpansPerLayer, "spans.csv");
        Limit(data.BulkTags.Select(s => s.Layer), ColorLayerLimits.BulkTagsPerLayer, "bulk-tags.csv");

        if (problems.Count > 0)
        {
            throw new InvalidDataException($"The colour layer seed has {problems.Count} problem(s): {string.Join("; ", problems.Take(MaxProblems))}");
        }

        void Limit(IEnumerable<string> lines, int limit, string file) =>
            problems.AddRange(lines.GroupBy(l => l).Where(g => g.Count() > limit).Select(g => $"{file}: more than {limit} lines for layer {g.Key}"));

        static IEnumerable<(T Line, int Number)> Numbered<T>(IReadOnlyList<T> lines) => lines.Select((l, i) => (l, i + 2));

        static bool Unique<T>(IEnumerable<T> values)
        {
            var seen = new HashSet<T>();

            return values.All(seen.Add);
        }
    }

    [GeneratedRegex("^[0-9a-f]{8}$")]
    private static partial Regex HashPattern();
}
