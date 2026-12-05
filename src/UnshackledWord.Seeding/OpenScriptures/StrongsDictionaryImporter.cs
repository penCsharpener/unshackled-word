using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Seeding.Abstractions;

namespace UnshackledWord.Seeding.OpenScriptures;

/// <summary>
/// Fills <c>StrongsDictionary</c> from the Open Scriptures Strong's dictionaries (roadmap 0034.5): download at the pinned commit, parse both files, replace
/// the table in one transaction. Skipped when the table already holds exactly that commit, so a second run changes nothing. A new commit in the settings
/// replaces all rows. Entries the parser rejects are logged, not stored.
/// </summary>
public sealed class StrongsDictionaryImporter : IRunner
{
    private readonly StrongsDictionaryDownloader _downloader;
    private readonly IStrongsDictionaryRepository _repository;
    private readonly ILogger<StrongsDictionaryImporter> _logger;

    public StrongsDictionaryImporter(StrongsDictionaryDownloader downloader, IStrongsDictionaryRepository repository, ILogger<StrongsDictionaryImporter> logger)
    {
        _downloader = downloader;
        _repository = repository;
        _logger = logger;
    }

    public async Task Run(CancellationToken token = default)
    {
        var commit = _downloader.Commit;
        if (!string.IsNullOrWhiteSpace(commit) && await _repository.GetImportedCommitAsync(token) == commit)
        {
            _logger.LogInformation("Strong's dictionaries of {Commit} are already imported", commit);

            return;
        }

        var files = await _downloader.DownloadAsync(token);
        var greek = StrongsDictionaryParser.Parse(await File.ReadAllTextAsync(files.GreekPath, token));
        var hebrew = StrongsDictionaryParser.Parse(await File.ReadAllTextAsync(files.HebrewPath, token));

        var entries = greek.Entries.Concat(hebrew.Entries).OrderBy(e => e.Key, StringComparer.Ordinal).ToList();
        foreach (var key in greek.Rejected.Concat(hebrew.Rejected))
        {
            _logger.LogWarning("Strong's dictionary entry {Key} rejected (bad key, no lemma or duplicate)", key);
        }

        var inserted = await _repository.ReplaceAsync(files.Commit, entries, token);
        _logger.LogInformation(
            "Strong's dictionaries of {Commit} imported: {Greek} Greek, {Hebrew} Hebrew entries, {Rejected} rejected, {Inserted} rows",
            files.Commit, greek.Entries.Count, hebrew.Entries.Count, greek.Rejected.Count + hebrew.Rejected.Count, inserted);
    }
}
