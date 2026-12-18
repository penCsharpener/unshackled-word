using UnshackledWord.Application.Features.GrammarForms;

namespace UnshackledWord.Tooling.SeedDb.Services.RepoSeed.Verbs;

/// <summary>
/// <c>grammar-forms</c> (roadmap 0037.1): rebuilds the derived tables <c>LemmaFormGroups</c> and <c>LemmaForms</c> of the Grammatik page through
/// <see cref="GrammarFormsRebuildService"/> (Greek NT so far; advisory lock, run row in <c>LemmaFormRebuilds</c>, atomic replace).
/// Exit codes: 0 succeeded, 1 failed (old rows kept), 3 another rebuild is running.
/// </summary>
public sealed class GrammarFormsVerb : ISeedVerb
{
    private readonly GrammarFormsRebuildService _rebuild;
    private readonly ILogger<GrammarFormsVerb> _logger;

    public GrammarFormsVerb(GrammarFormsRebuildService rebuild, ILogger<GrammarFormsVerb> logger)
    {
        _rebuild = rebuild;
        _logger = logger;
    }

    public string Name => "grammar-forms";

    public async Task<int> RunAsync(VerbArguments arguments, CancellationToken token)
    {
        var result = await _rebuild.RebuildAsync(token);
        switch (result.Status)
        {
            case GrammarFormsRebuildStatus.Succeeded:
                _logger.LogInformation("Grammar forms rebuilt: run {RunId}, {Groups} groups, {Rows} rows, {Skipped} words skipped, {Duration:F1} s",
                    result.RunId, result.Groups, result.Rows, result.SkippedWords, result.DurationMs / 1000.0);
                return 0;
            case GrammarFormsRebuildStatus.Busy:
                _logger.LogError("Another grammar forms rebuild is running; nothing written");
                return 3;
            default:
                _logger.LogError("Grammar forms rebuild failed (run {RunId}): {Error}", result.RunId, result.Error);
                return 1;
        }
    }
}
