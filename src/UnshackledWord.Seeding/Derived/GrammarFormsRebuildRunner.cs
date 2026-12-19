using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Seeding.Abstractions;

namespace UnshackledWord.Seeding.Derived;

/// <summary>
/// Full rebuild of the derived forms tables of the Grammatik page (roadmap 0037.1/0037.5/0037.6b; same code as the SeedDb verb <c>grammar-forms</c>): groups and forms from the STEP
/// words and the LXX, the added forms copied in. Runs after the STEP and LXX steps and the additions seed; the glosses (keyed by lemma key) follow.
/// </summary>
public sealed class GrammarFormsRebuildRunner : IRunner
{
    private readonly GrammarFormsRebuildService _rebuild;
    private readonly ILogger<GrammarFormsRebuildRunner> _logger;

    public GrammarFormsRebuildRunner(GrammarFormsRebuildService rebuild, ILogger<GrammarFormsRebuildRunner> logger)
    {
        _rebuild = rebuild;
        _logger = logger;
    }

    public async Task Run(CancellationToken token = default)
    {
        var result = await _rebuild.RebuildAsync(token);
        switch (result.Status)
        {
            case GrammarFormsRebuildStatus.Succeeded:
                _logger.LogInformation("Grammar forms rebuilt: run {RunId}, {Groups} groups, {Rows} rows, {Skipped} words skipped", result.RunId, result.Groups, result.Rows, result.SkippedWords);
                return;
            case GrammarFormsRebuildStatus.Busy:
                throw new InvalidOperationException("Another grammar forms rebuild is running; nothing written");
            default:
                throw new InvalidOperationException($"Grammar forms rebuild failed (run {result.RunId}): {result.Error}");
        }
    }
}
