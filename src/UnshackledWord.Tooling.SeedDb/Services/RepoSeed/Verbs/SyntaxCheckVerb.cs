using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Lxx;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Seeding.Macula;

namespace UnshackledWord.Tooling.SeedDb.Services.RepoSeed.Verbs;

/// <summary>
/// <c>syntax-check</c> (roadmap 0033.4): recomputes the alignment of the MACULA words with the STEP words (<see cref="MaculaAlignmentService"/>, which
/// writes <c>StepWordId</c> only where it changed) and matches the LXX equivalents again (<see cref="LxxEquivalentService"/>), writes <c>temp/syntax/macula-alignment.tsv</c> (one row per book and language) and logs the totals per
/// language. Needs the MACULA and STEP tables filled. Exit code 0, 1 when no MACULA token is imported.
/// </summary>
public sealed class SyntaxCheckVerb : ISeedVerb
{
    private readonly MaculaAlignmentService _alignment;
    private readonly LxxEquivalentService _lxxEquivalents;
    private readonly IFileService _fileService;
    private readonly DatabaseSeedSettings _options;
    private readonly ILogger<SyntaxCheckVerb> _logger;

    public SyntaxCheckVerb(MaculaAlignmentService alignment, LxxEquivalentService lxxEquivalents, IFileService fileService, IOptions<AppSettings> options, ILogger<SyntaxCheckVerb> logger)
    {
        _alignment = alignment;
        _lxxEquivalents = lxxEquivalents;
        _fileService = fileService;
        _options = options.Value.DatabaseSeeding;
        _logger = logger;
    }

    public string Name => "syntax-check";

    public async Task<int> RunAsync(VerbArguments arguments, CancellationToken token)
    {
        var reports = await _alignment.AlignAllAsync(token);
        if (reports.Count == 0)
        {
            _logger.LogError("No MACULA tokens are imported. Run the MACULA step first.");
            return 1;
        }

        await _lxxEquivalents.MatchAllAsync(token);

        var tsv = new StringBuilder("Language\tBibleBookId\tBook\tMaculaWords\tMaculaAligned\tMaculaPercent\tStepWords\tStepAligned\tStepPercent\n");
        foreach (var report in reports)
        {
            foreach (var book in report.Books)
            {
                tsv.Append(report.Language).Append('\t').Append(book.BibleBookId).Append('\t').Append(book.Code).Append('\t')
                    .Append(book.MaculaWords).Append('\t').Append(book.MaculaAligned).Append('\t').Append(Percent(book.MaculaRate)).Append('\t')
                    .Append(book.StepWords).Append('\t').Append(book.StepAligned).Append('\t').Append(Percent(book.StepRate)).Append('\n');
            }

            _logger.LogInformation("{Language}: {Aligned} of {Words} MACULA words aligned ({Rate} %), {StepAligned} of {StepWords} STEP words ({StepRate} %)",
                report.Language, report.MaculaAligned, report.MaculaWords, Percent(report.MaculaRate), report.StepAligned, report.StepWords, Percent(report.StepRate));
        }

        var directory = _fileService.Combine(_options.SolutionTempPath, "syntax");
        _fileService.CreateDirectoryIfNotExists(directory);
        var path = _fileService.Combine(directory, "macula-alignment.tsv");
        await _fileService.WriteAllTextAsync(path, tsv.ToString(), new UTF8Encoding(false), token);
        _logger.LogInformation("Report written to {Path}", path);
        return 0;
    }

    private static string Percent(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);
}
