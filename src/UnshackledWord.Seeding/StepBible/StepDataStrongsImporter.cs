using UnshackledWord.Application.Abstractions.Step;
using UnshackledWord.Application.Features.Lxx;
using UnshackledWord.Domain.Models.Dbo.Step;
using UnshackledWord.Domain.Models.Extensions;
using UnshackledWord.Seeding.Abstractions;

namespace UnshackledWord.Seeding.StepBible;

/// <summary>
/// Imports the extended Strong's lists (<c>StepStrongsLexicon</c>). The LXX equivalents of MACULA take their numbers from it, so they are matched again
/// when entries were read (roadmap 0043.3); a filled table is not read again.
/// </summary>
public sealed class StepDataStrongsImporter : IRunner
{
    private readonly StepGithubDownloader _githubDownloader;
    private readonly StepHebrewStrongsStrategy _hebrewStrongsStrategy;
    private readonly StepGreekStrongsStrategy _greekStrongsStrategy;
    private readonly IStepStrongsRepository _stepStrongsRepository;
    private readonly LxxEquivalentService _lxxEquivalents;

    public StepDataStrongsImporter(StepGithubDownloader githubDownloader,
        StepHebrewStrongsStrategy hebrewStrongsStrategy,
        StepGreekStrongsStrategy greekStrongsStrategy,
        IStepStrongsRepository stepStrongsRepository,
        LxxEquivalentService lxxEquivalents)
    {
        _githubDownloader = githubDownloader;
        _hebrewStrongsStrategy = hebrewStrongsStrategy;
        _greekStrongsStrategy = greekStrongsStrategy;
        _stepStrongsRepository = stepStrongsRepository;
        _lxxEquivalents = lxxEquivalents;
    }

        public async Task Run(CancellationToken token = default)
    {
        var files = await _githubDownloader.DownloadFileAsync(token);
        var totalStrongs = new List<StepStrongsLexiconDbo>();

        foreach (var file in files.Where(x => x.Contains("Extended Strongs for")))
        {
            if (file.Contains("Extended Strongs for Greek"))
            {
                var entries = await _greekStrongsStrategy.SaveToDatabase(file, token);
                totalStrongs.AddRange(entries.ToDbo());
                continue;
            }

            if (file.Contains("Extended Strongs for Hebrew"))
            {
                var entries = await _hebrewStrongsStrategy.SaveToDatabase(file, token);
                totalStrongs.AddRange(entries.ToDbo());
            }
        }

        await _stepStrongsRepository.BulkInsertAsync(totalStrongs.EnumerateWithIds().ToArray(), token);
        if (totalStrongs.Count > 0)
        {
            await _lxxEquivalents.MatchAllAsync(token);
        }
    }
}
