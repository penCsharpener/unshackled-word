using System.Diagnostics;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Features.Macula;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Seeding.Abstractions;

namespace UnshackledWord.Seeding.Macula;

/// <summary>
/// SeedDb pipeline step of roadmaps 0033.3 and 0033.4: loads the MACULA token TSVs into <c>MaculaGreekTokens</c> / <c>MaculaHebrewTokens</c>, derives head,
/// label and elision of every token from the syntax trees (<c>nodes/*.xml</c>, streamed sentence by sentence, see <see cref="MaculaHeadResolver"/>) and
/// aligns the words with the STEP words (<see cref="MaculaAlignmentService"/>). The tables are rebuildable caches, so a language is truncated and reloaded
/// whenever the pinned commit differs from the one recorded in <c>MaculaImports</c> (or no token has a head yet). With an unchanged commit nothing is downloaded or
/// reloaded, only the alignment is computed again: it writes just the changed rows, so running the step once brings an existing installation the result of a corrected
/// aligner. Optional step: not part of a default full run.
/// </summary>
public sealed class MaculaImporter : IRunner
{
    private readonly MaculaDownloader _downloader;
    private readonly IMaculaTokenRepository _repository;
    private readonly MaculaAlignmentService _alignment;
    private readonly MaculaSettings _settings;
    private readonly ILogger<MaculaImporter> _logger;

    public MaculaImporter(MaculaDownloader downloader, IMaculaTokenRepository repository, MaculaAlignmentService alignment, IOptions<AppSettings> options, ILogger<MaculaImporter> logger)
    {
        _downloader = downloader;
        _repository = repository;
        _alignment = alignment;
        _settings = options.Value.DatabaseSeeding.Macula;
        _logger = logger;
    }

    public async Task Run(CancellationToken token = default)
    {
        var pending = new List<(string Language, string Commit)>();
        foreach (var (language, commit) in new[] { (MaculaLanguages.Greek, _settings.GreekCommit), (MaculaLanguages.Hebrew, _settings.HebrewCommit) })
        {
            if (await _repository.GetImportedCommitAsync(language, token) != commit)
            {
                pending.Add((language, commit));
            }
        }

        if (pending.Count == 0)
        {
            _logger.LogInformation("MACULA up to date, no import, only the alignment is checked");
            await _alignment.AlignAllAsync(token);
            return;
        }

        var files = await _downloader.DownloadAsync(includeNodes: true, token);
        foreach (var (language, commit) in pending)
        {
            var watch = Stopwatch.StartNew();
            var path = files.Single(f => f.Language == language).TsvPath;
            using var reader = new StreamReader(path, System.Text.Encoding.UTF8);
            var tokens = (language == MaculaLanguages.Greek ? MaculaTsvParser.ParseGreek(reader) : MaculaTsvParser.ParseHebrew(reader)).ToList();
            var nodesDirectory = files.Single(f => f.Language == language).NodesDirectory;
            tokens = WithHeads(tokens, ResolveHeads(nodesDirectory));
            var inserted = await _repository.ReplaceAsync(language, commit, tokens, token);
            _logger.LogInformation("MACULA {Language} imported in {Seconds:0.0} s: {Tokens} tokens from commit {Commit}", language, watch.Elapsed.TotalSeconds, inserted, commit);
        }

        await _alignment.AlignAllAsync(token);
    }

    /// <summary>Reads every node file of a directory (in name order) and resolves the head of each token, one sentence at a time.</summary>
    public static Dictionary<string, MaculaHead> ResolveHeads(string nodesDirectory)
    {
        var heads = new Dictionary<string, MaculaHead>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(nodesDirectory, "*.xml").Order(StringComparer.Ordinal))
        {
            using var stream = File.OpenRead(file);
            foreach (var sentence in MaculaNodesParser.Parse(stream))
            {
                foreach (var head in MaculaHeadResolver.Resolve(sentence.Root))
                {
                    heads[head.TokenId] = head;
                }
            }
        }

        return heads;
    }

    /// <summary>Copies head, label and elision onto the tokens; a token no tree mentions keeps no head and the label <c>rel</c>.</summary>
    public static List<MaculaToken> WithHeads(List<MaculaToken> tokens, IReadOnlyDictionary<string, MaculaHead> heads)
    {
        for (var i = 0; i < tokens.Count; i++)
        {
            if (heads.TryGetValue(tokens[i].Id, out var head))
            {
                tokens[i] = tokens[i] with { HeadId = head.HeadId, Relation = head.Relation, HeadElided = head.HeadElided };
            }
        }

        return tokens;
    }
}
