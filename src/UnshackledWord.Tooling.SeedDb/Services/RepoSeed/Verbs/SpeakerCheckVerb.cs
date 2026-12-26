using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.Models.Settings;

namespace UnshackledWord.Tooling.SeedDb.Services.RepoSeed.Verbs;

/// <summary>
/// <c>speaker-check [--level N] [--dump]</c> (roadmap 0041.5g): compares the speaker colours of the German words and of the Septuagint with those of the
/// original words over the whole Bible. Writes <c>temp/speakers/consistency-german.tsv</c> (one row per German word that differs),
/// <c>consistency-lxx.tsv</c> (one row per verse) and, with <c>--dump</c>, <c>consistency-coloured.tsv</c> (every coloured German word, to compare two
/// runs); logs the totals per testament. Level 200 (default) is that of the reader. Reads only; exit code 0, 1 when no German word is coloured.
/// </summary>
public sealed class SpeakerCheckVerb : ISeedVerb
{
    private readonly SpeakerConsistencyService _service;
    private readonly IFileService _fileService;
    private readonly DatabaseSeedSettings _options;
    private readonly ILogger<SpeakerCheckVerb> _logger;

    public SpeakerCheckVerb(SpeakerConsistencyService service, IFileService fileService, IOptions<AppSettings> options, ILogger<SpeakerCheckVerb> logger)
    {
        _service = service;
        _fileService = fileService;
        _options = options.Value.DatabaseSeeding;
        _logger = logger;
    }

    public string Name => "speaker-check";

    public async Task<int> RunAsync(VerbArguments arguments, CancellationToken token)
    {
        var level = int.TryParse(arguments.Get("--level"), CultureInfo.InvariantCulture, out var given) ? given : 200;
        var report = await _service.RunAsync(level, token);
        var directory = _fileService.Combine(_options.SolutionTempPath, "speakers");
        _fileService.CreateDirectoryIfNotExists(directory);

        string Name(int? id) => id is { } speaker ? report.Speakers.GetValueOrDefault(speaker)?.Key ?? speaker.ToString(CultureInfo.InvariantCulture) : "-";

        var german = new StringBuilder("Testament\tBibleBookId\tChapter\tVerse\tPosition\tWord\tCase\tSpeaker\tLinked\n");
        foreach (var (bookId, found, word) in report.German)
        {
            german.Append(bookId < 40 ? "OT" : "NT").Append('\t').Append(bookId).Append('\t').Append(word.HebRefId / 1000 % 1000).Append('\t')
                .Append(word.HebRefId % 1000).Append('\t').Append(word.Position).Append('\t').Append(word.Text).Append('\t').Append(found).Append('\t')
                .Append(Name(word.Value?.SpeakerId)).Append('\t')
                .AppendJoin(' ', word.Linked.Select(w => $"{w.Text}={Name(w.Value?.SpeakerId)}")).Append('\n');
        }

        await WriteAsync(directory, "consistency-german.tsv", german, token);

        var cases = Enum.GetValues<SpeakerLxxCase>();
        var lxx = new StringBuilder("BibleBookId\tChapter\tVerse\t").AppendJoin('\t', cases).Append('\n');
        foreach (var verse in report.Lxx)
        {
            lxx.Append(verse.HebRefId / 1_000_000).Append('\t').Append(verse.HebRefId / 1000 % 1000).Append('\t').Append(verse.HebRefId % 1000).Append('\t')
                .AppendJoin('\t', cases.Select(c => verse.Cases.GetValueOrDefault(c))).Append('\n');
        }

        await WriteAsync(directory, "consistency-lxx.tsv", lxx, token);

        if (arguments.Has("--dump"))
        {
            var dump = new StringBuilder("HebRefId\tPosition\tWord\tSpeaker\n");
            foreach (var (hebRefId, position, text, speaker) in report.Coloured)
            {
                dump.Append(hebRefId).Append('\t').Append(position).Append('\t').Append(text).Append('\t').Append(Name(speaker)).Append('\n');
            }

            await WriteAsync(directory, "consistency-coloured.tsv", dump, token);
        }

        foreach (var old in new[] { true, false })
        {
            var found = report.German.Where(f => f.BibleBookId < 40 == old).ToList();
            _logger.LogInformation(
                "{Testament} German: {Words} words, {Coloured} coloured; (a) differs {Differs}, (b) missing {Missing}, (c) unsupported {Unsupported}, "
                + "uncoloured with disagreeing originals {Mixed}",
                old ? "OT" : "NT", report.GermanWords.GetValueOrDefault(old), report.GermanColoured.GetValueOrDefault(old),
                found.Count(f => f.Case == SpeakerGermanCase.Differs), found.Count(f => f.Case == SpeakerGermanCase.Missing),
                found.Count(f => f.Case == SpeakerGermanCase.Unsupported), found.Count(f => f.Case == SpeakerGermanCase.Mixed));
        }

        _logger.LogInformation("Septuagint, links readers see: {Cases}",
            string.Join(", ", cases.Select(c => $"{c} {report.Lxx.Sum(v => v.Cases.GetValueOrDefault(c))}")));
        _logger.LogInformation("Septuagint, with proposed links too: {Cases}",
            string.Join(", ", cases.Select(c => $"{c} {report.LxxWithProposed.GetValueOrDefault(c)}")));
        _logger.LogInformation("Report written to {Path}", directory);
        return report.Coloured.Count > 0 ? 0 : 1;
    }

    private Task WriteAsync(string directory, string file, StringBuilder content, CancellationToken token) =>
        _fileService.WriteAllTextAsync(_fileService.Combine(directory, file), content.ToString(), new UTF8Encoding(false), token);
}
