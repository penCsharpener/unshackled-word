using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.GrammarForms.Glosses;

namespace UnshackledWord.Infrastructure.GrammarForms.Glosses;

/// <summary>
/// The run loop of mode <c>form-gloss</c> (roadmap 0037.7): selects the lemma groups of the run's language and part of speech (<c>BibleBookId</c>, see
/// <see cref="FormGlossSelection"/>) with codes without gloss, most frequent first, up to the run's group cap (<c>ToRefId</c>), and asks the model once per group
/// (<see cref="FormGlosser"/>). Accepted glosses become proposals with the run id; rejected answers are listed in <c>LemmaFormGlossRunItems</c> and not asked again
/// by later runs. Resume selects again (only codes without gloss). Stops before the group whose estimated cost or tokens would pass the run's caps.
/// </summary>
public sealed class FormGlossRunExecutor
{
    public const int MaxConsecutiveFailures = 3;

    private readonly FormGlossRepository _repository;
    private readonly FormGlosser _glosser;
    private readonly IAgentRunRepository _runs;
    private readonly IAgentModelClientFactory _clients;
    private readonly IAgentPromptProvider _prompts;
    private readonly AgentProfiles _profiles;
    private readonly IAiKeyResolver _keys;
    private readonly ILogger<FormGlossRunExecutor> _logger;

    public FormGlossRunExecutor(FormGlossRepository repository, FormGlosser glosser, IAgentRunRepository runs, IAgentModelClientFactory clients, IAgentPromptProvider prompts,
        IAiKeyResolver keys, IConfiguration configuration, ILogger<FormGlossRunExecutor> logger)
    {
        _repository = repository;
        _glosser = glosser;
        _runs = runs;
        _clients = clients;
        _prompts = prompts;
        _keys = keys;
        _profiles = AgentProfiles.From(configuration);
        _logger = logger;
    }

    /// <summary>Runs (or continues) the run to the end; never throws except for shutdown (<paramref name="stop"/>), which leaves the run <c>failed</c> and resumable.</summary>
    public async Task RunAsync(int runId, CancellationToken stop = default)
    {
        var run = await _runs.GetRunAsync(runId, CancellationToken.None);

        if (run is null)
        {
            return;
        }

        try
        {
            await ExecuteAsync(run, stop);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            await _runs.SetRunStatusUnlessCancelledAsync(runId, AgentRunStatuses.Failed, "Interrupted by shutdown; resume continues with the codes without gloss.", CancellationToken.None);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Form gloss run {RunId} failed", runId);
            await _runs.SetRunStatusUnlessCancelledAsync(runId, AgentRunStatuses.Failed, $"{e.GetType().Name}: {e.Message}", CancellationToken.None);
        }
    }

    private async Task ExecuteAsync(AgentRunRecord run, CancellationToken stop)
    {
        if (_profiles.Find(run.Profile) is not { } profile)
        {
            await _runs.SetRunStatusUnlessCancelledAsync(run.Id, AgentRunStatuses.Failed, $"Profile '{run.Profile}' is not configured (AgentMapping:Profiles).", CancellationToken.None);

            return;
        }

        if (FormGlossSelection.Decode(run.BibleBookId) is not { } selection)
        {
            await _runs.SetRunStatusUnlessCancelledAsync(run.Id, AgentRunStatuses.Failed, $"BibleBookId {run.BibleBookId} is no form-gloss selection.", CancellationToken.None);

            return;
        }

        var (key, keyError) = await AgentRunKey.ResolveAsync(_keys, _clients, profile, run, token: CancellationToken.None);

        if (key is null)
        {
            await _runs.SetRunStatusUnlessCancelledAsync(run.Id, AgentRunStatuses.Failed, keyError, CancellationToken.None);

            return;
        }

        var prompt = _prompts.GetVersion(AgentPromptProvider.FormGlossLanguage, run.PromptVersion);

        if (!await _runs.SetRunStatusUnlessCancelledAsync(run.Id, AgentRunStatuses.Running, run.StatusNote, CancellationToken.None))
        {
            return;
        }

        var groups = await _repository.PlanAsync(selection, Math.Max(1, run.ToRefId), run.IncludeConfirmed, token: stop);
        var prefixTokens = FormGlossPackage.EstimateTokens(prompt.StaticPrefix);
        var tokens = run.InputTokens + run.OutputTokens;
        var cost = run.CostUsd;
        int proposed = 0, rejected = 0, failed = 0, consecutiveFailures = 0;
        var status = AgentRunStatuses.Completed;
        string? stopNote = null;

        foreach (var group in groups)
        {
            stop.ThrowIfCancellationRequested();

            if (await _runs.GetRunStatusAsync(run.Id, CancellationToken.None) == AgentRunStatuses.Cancelled)
            {
                status = AgentRunStatuses.Cancelled;

                break;
            }

            var inputTokens = prefixTokens + FormGlossPackage.EstimatePackageTokens(group);
            var outputTokens = FormGlossPackage.EstimateOutputTokens(group.Codes.Count);
            var groupCost = profile.Cost(run.Model, inputTokens, 0, outputTokens);

            if ((run.MaxTokens is { } maxTokens && tokens + inputTokens + outputTokens > maxTokens) || (run.MaxCostUsd is { } maxCost && cost + groupCost > maxCost))
            {
                status = AgentRunStatuses.BudgetExceeded;
                stopNote = $"Stopped before {group.LemmaKey}: the next call would exceed a cap. Raise the cap and resume to continue.";

                break;
            }

            if (await key.CheckAsync(CancellationToken.None) is { } keyNote)
            {
                status = AgentRunStatuses.Failed;
                stopNote = keyNote;

                break;
            }

            try
            {
                var result = await _glosser.GlossAsync(key.Client, profile, prompt, run, group, stop);
                tokens += result.Tokens;
                cost += result.Cost;
                consecutiveFailures = 0;
                await key.SucceededAsync(CancellationToken.None);

                foreach (var item in result.Items)
                {
                    if (item.Proposed)
                    {
                        proposed++;
                    }
                    else
                    {
                        rejected++;
                        await _repository.SetItemAsync(run.Id, item.LemmaKey, item.Code, item.Suffix, item.Reason ?? "Rejected.", CancellationToken.None);
                    }
                }
            }
            catch (AgentModelException e)
            {
                var usedCost = profile.Cost(run.Model, e.InputTokens, e.CachedInputTokens, e.OutputTokens);
                await _runs.AddRunUsageAsync(run.Id, e.InputTokens, e.CachedInputTokens, e.OutputTokens, usedCost, CancellationToken.None);
                tokens += e.InputTokens + e.OutputTokens;
                cost += usedCost;
                failed += group.Codes.Count;
                consecutiveFailures++;
                _logger.LogWarning(e, "Form gloss run {RunId}: {LemmaKey} failed ({Kind})", run.Id, group.LemmaKey, e.Kind);

                if (e.Kind is AgentModelErrorKind.Auth)
                {
                    status = AgentRunStatuses.Failed;
                    stopNote = $"Stopped at {group.LemmaKey}: {await key.RejectedAsync(e, CancellationToken.None)}";

                    break;
                }

                if (e.Kind is AgentModelErrorKind.BadRequest || consecutiveFailures >= MaxConsecutiveFailures)
                {
                    status = AgentRunStatuses.Failed;
                    stopNote = $"Stopped at {group.LemmaKey}: {e.Kind}: {e.Message}";

                    break;
                }
            }
        }

        var summary = $"Proposed {proposed} glosses in {groups.Count} lemma groups, {rejected} rejected by the validator, {failed} not answered after failed calls.";
        await _runs.SetRunStatusUnlessCancelledAsync(run.Id, status, stopNote is null ? summary : $"{summary} {stopNote}", CancellationToken.None);
    }
}
