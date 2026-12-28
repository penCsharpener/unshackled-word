using System.Collections.Concurrent;
using System.Data;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Application.Features.Revision;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Infrastructure.ColorLayers;

namespace UnshackledWord.Tooling.SeedDb.Services.RepoSeed.Verbs;

/// <summary>
/// <c>color-spans-check [--level N]</c> (roadmap 0044.4b): makes a reader tag of every test selection (each piece of a verse between two punctuation
/// marks with at least two words), saves it with <see cref="ColorChapterService"/> and <see cref="ColorSpanRepository"/>, reads the chapter back and
/// compares the German words with the selection. Every chapter runs in its own transaction that is rolled back, so no data stays (only identity values
/// are used up). The creator of the temporary layer is the first user of the database. Level 0 (default) is the unrevised Elb1871. Writes
/// <c>temp/color-spans/mismatches.tsv</c>; exit code 1 when a selection with a source word does not come back exactly.
/// </summary>
public sealed partial class ColorSpansCheckVerb : ISeedVerb
{
    private readonly IDbConnectionFactory _factory;
    private readonly ISpeakerChapterRepository _words;
    private readonly IVerseMappingRepository _originals;
    private readonly IFileService _fileService;
    private readonly DatabaseSeedSettings _options;
    private readonly ILogger<ColorSpansCheckVerb> _logger;

    public ColorSpansCheckVerb(IDbConnectionFactory factory, ISpeakerChapterRepository words, IVerseMappingRepository originals,
        IFileService fileService, IOptions<AppSettings> options, ILogger<ColorSpansCheckVerb> logger)
    {
        _factory = factory;
        _words = words;
        _originals = originals;
        _fileService = fileService;
        _options = options.Value.DatabaseSeeding;
        _logger = logger;
    }

    public string Name => "color-spans-check";

    private sealed class Totals
    {
        public int Selections, Refused, Exact, Different, Failed, NoCorrection, FewCorrections, ManyCorrections, OneRun, TwoRuns, MoreRuns, NoRun;
    }

    public async Task<int> RunAsync(VerbArguments arguments, CancellationToken token)
    {
        var level = int.TryParse(arguments.Get("--level"), CultureInfo.InvariantCulture, out var given) ? given : RevisionSql.BaseOnlyLevel;

        int? userId;
        List<(int Book, int Chapter)> chapters;
        using (var connection = await _factory.CreateDbConnectionAsync(token))
        {
            const string user = """
                                SELECT min(u."Id")
                                FROM "unshackled-word"."Users" u
                                """;
            const string all = """
                               SELECT DISTINCT ew."BibleBookId"::int4
                                    , (ew."HebRefId" / 1000 % 1000)::int4
                               FROM "unshackled-word"."Elb1871Words" ew
                               ORDER BY 1, 2
                               """;
            userId = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(user, cancellationToken: token));
            chapters = (await connection.QueryAsync<(int, int)>(new CommandDefinition(all, cancellationToken: token))).AsList();
        }

        if (userId is null)
        {
            _logger.LogError("The check needs one user in the database as creator of the temporary layer");
            return 1;
        }

        var old = new Totals();
        var young = new Totals();
        var mismatches = new ConcurrentQueue<(int Book, int Chapter, string Line)>();
        var done = 0;
        await Parallel.ForEachAsync(chapters, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = token }, async (c, t) =>
        {
            await CheckChapterAsync(userId.Value, c.Book, c.Chapter, level, c.Book < 40 ? old : young, mismatches, t);
            var count = Interlocked.Increment(ref done);
            if (count % 100 == 0)
            {
                _logger.LogInformation("{Done} of {All} chapters checked", count, chapters.Count);
            }
        });

        var directory = _fileService.Combine(_options.SolutionTempPath, "color-spans");
        _fileService.CreateDirectoryIfNotExists(directory);
        var report = new StringBuilder("BibleBookId\tChapter\tVerse\tSelected\tCameBack\n");
        foreach (var (_, _, line) in mismatches.OrderBy(m => m.Book).ThenBy(m => m.Chapter))
        {
            report.Append(line).Append('\n');
        }

        await _fileService.WriteAllTextAsync(_fileService.Combine(directory, "mismatches.tsv"), report.ToString(), new UTF8Encoding(false), token);

        foreach (var (testament, total) in new[] { ("OT", old), ("NT", young) })
        {
            var saved = total.Selections - total.Refused - total.Failed;
            _logger.LogInformation(
                "{Testament}: {Selections} selections, {Refused} without source word (refused), {Failed} not saved for another reason; "
                + "of {Saved} saved, {Exact} came back exactly and {Different} differ",
                testament, total.Selections, total.Refused, total.Failed, saved, total.Exact, total.Different);
            _logger.LogInformation("{Testament} corrections stored: none {None}, one to three {Few}, more {Many}",
                testament, total.NoCorrection, total.FewCorrections, total.ManyCorrections);
            _logger.LogInformation("{Testament} runs in the original: one {One}, two {Two}, three or more {More}, none {Zero}",
                testament, total.OneRun, total.TwoRuns, total.MoreRuns, total.NoRun);
        }

        _logger.LogInformation("Report written to {Path}", directory);
        return old.Different + old.Failed + young.Different + young.Failed == 0 && old.Exact + young.Exact > 0 ? 0 : 1;
    }

    private async Task CheckChapterAsync(int userId, int book, int chapter, int level, Totals totals,
        ConcurrentQueue<(int, int, string)> mismatches, CancellationToken token)
    {
        // one chapter is loaded once, not once per selection
        var cache = new ConcurrentDictionary<string, object?>();
        var words = Cached(_words, cache);
        var originals = Cached(_originals, cache);

        var (from, to) = RevisionSql.ChapterRange(book, chapter);
        var rows = (await words.GetGermanRowsAsync(book, chapter, level, token)).Where(r => r.HebRefId >= from && r.HebRefId <= to).ToList();
        var selections = Selections(rows).ToList();
        if (selections.Count == 0)
        {
            return;
        }

        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var layer = await ColorLayerRepository.CreateLayerAsync(connection, transaction, userId, $"color-spans-check {book} {chapter}", null, token);
        var style = await ColorLayerRepository.CreateStyleAsync(connection, transaction, userId, layer.Id,
            new ColorStyleValues("check", null, "yellow", null, null, false, null, null, null, null, null, false, false), token);
        if (layer.Status != ColorWriteStatus.Ok || style.Status != ColorWriteStatus.Ok)
        {
            throw new InvalidOperationException($"Temporary layer not created: {layer.Status}, {style.Status}");
        }

        var reading = false;
        var written = 0;
        var records = new List<ColorSpanRecord>();
        var layers = Proxy<IColorLayerRepository>((method, args) => method.Name == nameof(IColorLayerRepository.ListAsync)
            ? ColorLayerRepository.ListAsync(connection, transaction, (ColorLayerViewer)args[0]!, (int?)args[1], token)
            : throw new NotSupportedException(method.Name));
        var spans = Proxy<IColorSpanRepository>((method, args) => method.Name switch
        {
            nameof(IColorSpanRepository.CreateAsync) => Create((ColorSpanValues)args[2]!),
            // while saving, the chapter the service answers with stays empty: it is read once, after all tags are saved
            nameof(IColorSpanRepository.ListAsync) => List(),
            _ => throw new NotSupportedException(method.Name),
        });
        var service = new ColorChapterService(layers, spans, words, originals);
        var viewer = new ColorLayerViewer(userId, false);

        var saved = new Dictionary<string, HashSet<SpeakerWordKey>>();
        foreach (var (verse, positions) in selections)
        {
            Interlocked.Increment(ref totals.Selections);
            written = 0;
            var result = await service.CreateAsync(viewer, new CreateColorSpanRequest
            {
                Id = layer.Id,
                StyleId = style.Id,
                BibleBookId = book,
                Chapter = chapter,
                Level = level,
                Verses = [new ColorSpanVerse { Verse = verse % 1000, Positions = positions }],
            }, token);
            if (result.Error == ColorChapterService.NoCounterpart)
            {
                Interlocked.Increment(ref totals.Refused);
            }
            else if (written == 0)
            {
                Interlocked.Increment(ref totals.Failed);
                mismatches.Enqueue((book, chapter, $"{book}\t{chapter}\t{verse % 1000}\t{string.Join(' ', positions)}\t{result.Error ?? result.Status.ToString()}"));
            }
            else
            {
                saved.Add($"s{written}", positions.Select(p => new SpeakerWordKey(verse, p)).ToHashSet());
            }
        }

        reading = true;
        var answer = await service.GetAsync(viewer, layer.Id, book, chapter, level, token);
        var tags = answer!.Tags.ToDictionary(t => t.Id);
        var shown = rows.Select(r => new SpeakerWordKey(r.HebRefId, r.Position)).Distinct().ToList();
        var places = await OriginalPlacesAsync(words, originals, book, chapter, token);
        foreach (var record in records)
        {
            var corrections = record.German.Count;
            Interlocked.Increment(ref corrections == 0 ? ref totals.NoCorrection
                : ref corrections <= 3 ? ref totals.FewCorrections : ref totals.ManyCorrections);
        }

        foreach (var (id, selected) in saved)
        {
            var tag = tags.GetValueOrDefault(id);
            var back = shown
                .Where(k => tag?.German.Any(r => r.Verse == k.HebRefId % 1000 && r.From <= k.Position && k.Position <= r.To) == true)
                .ToHashSet();
            if (back.SetEquals(selected))
            {
                Interlocked.Increment(ref totals.Exact);
            }
            else
            {
                Interlocked.Increment(ref totals.Different);
                var verse = selected.First().HebRefId % 1000;
                mismatches.Enqueue((book, chapter, $"{book}\t{chapter}\t{verse}\t{string.Join(' ', selected.Select(k => k.Position).Order())}\t"
                    + string.Join(' ', back.Select(k => k.Position).Order())));
            }

            var runs = Runs(places, tag);
            Interlocked.Increment(ref runs == 0 ? ref totals.NoRun
                : ref runs == 1 ? ref totals.OneRun : ref runs == 2 ? ref totals.TwoRuns : ref totals.MoreRuns);
        }

        transaction.Rollback();
        return;

        async Task<ColorWriteResult> Create(ColorSpanValues values)
        {
            var result = await ColorSpanRepository.CreateAsync(connection, transaction, userId, layer.Id, values, token);
            written = result.Status == ColorWriteStatus.Ok ? result.Id : 0;
            return result;
        }

        async Task<IReadOnlyList<ColorSpanRecord>> List()
        {
            if (!reading)
            {
                return [];
            }

            records.AddRange(await ColorSpanRepository.ListAsync(connection, transaction, layer.Id, book, chapter, token));
            return records;
        }
    }

    /// <summary>The pieces between two punctuation marks with at least two words, verse by verse.</summary>
    private static IEnumerable<(int HebRefId, List<int> Positions)> Selections(IReadOnlyList<SpeakerGermanRow> rows)
    {
        foreach (var verse in rows.DistinctBy(r => (r.HebRefId, r.Position)).GroupBy(r => r.HebRefId))
        {
            var piece = new List<int>();
            foreach (var word in verse.OrderBy(r => r.Position))
            {
                piece.Add(word.Position);
                if (!PieceEnd().IsMatch(word.Text))
                {
                    continue;
                }

                if (piece.Count >= 2)
                {
                    yield return (verse.Key, piece);
                }

                piece = [];
            }

            if (piece.Count >= 2)
            {
                yield return (verse.Key, piece);
            }
        }
    }

    /// <summary>The original words of the chapter in the order of the answer: verse, position, occurrence at a shared position.</summary>
    private static async Task<List<(int Verse, int Position, int Occurrence)>> OriginalPlacesAsync(ISpeakerChapterRepository words,
        IVerseMappingRepository originals, int book, int chapter, CancellationToken token)
    {
        var hebrew = RevisionSql.IsHebrew(book);
        var all = (await originals.GetChapterOriginalWordsAsync(hebrew, book, chapter, token)).DistinctBy(o => o.Id).ToList();
        var known = (await words.GetStepValuesAsync(hebrew, all.Select(w => w.Id).ToList(), token)).Select(r => r.StepWordId).ToHashSet();

        return all.Where(w => known.Contains(w.Id))
            .GroupBy(w => (w.HebRefId, w.Position))
            .OrderBy(g => g.Key.HebRefId).ThenBy(g => g.Key.Position)
            .SelectMany(g => g.OrderBy(w => w.Id).Select((_, i) => (g.Key.HebRefId % 1000, g.Key.Position, i)))
            .ToList();
    }

    private static int Runs(List<(int Verse, int Position, int Occurrence)> places, ColorTagResponse? tag)
    {
        var runs = 0;
        var open = false;
        foreach (var (verse, position, occurrence) in places)
        {
            var coloured = tag is not null
                && (tag.Original.Any(r => r.Verse == verse && r.From <= position && position <= r.To)
                    || tag.OriginalShared?.Any(s => s.Verse == verse && s.Position == position && s.Occurrence == occurrence) == true);
            if (coloured && !open)
            {
                runs++;
            }

            open = coloured;
        }

        return runs;
    }

    private static T Cached<T>(T target, ConcurrentDictionary<string, object?> cache)
        where T : class =>
        Proxy<T>((method, args) =>
        {
            var key = method.Name + string.Join('|', args.Where(a => a is not CancellationToken)
                .Select(a => a is IEnumerable<int> ids ? string.Join(',', ids) : Convert.ToString(a, CultureInfo.InvariantCulture)));
            return cache.GetOrAdd(key, _ => method.Invoke(target, args));
        });

    private static T Proxy<T>(Func<MethodInfo, object?[], object?> handler)
        where T : class
    {
        var proxy = DispatchProxy.Create<T, Forwarder>();
        ((Forwarder)(object)proxy).Handler = handler;
        return proxy;
    }

    /// <summary>Base class of the proxies: the repositories are replaced without repeating their whole interfaces here.</summary>
    public class Forwarder : DispatchProxy
    {
        public Func<MethodInfo, object?[], object?> Handler { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Handler(targetMethod!, args ?? []);
    }

    [GeneratedRegex("""[.,;:!?]["»«)\]]*$""")]
    private static partial Regex PieceEnd();
}
