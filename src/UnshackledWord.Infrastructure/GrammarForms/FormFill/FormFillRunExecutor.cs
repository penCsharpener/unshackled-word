using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.GrammarForms.FormFill;

namespace UnshackledWord.Infrastructure.GrammarForms.FormFill;

/// <summary>
/// The run loop of mode <c>form-fill</c> (roadmap 0037.11): selects the lemma groups of the run's language and part of speech (<c>BibleBookId</c>, see
/// <c>FormGlossSelection</c>) with slots without addition, most frequent first, up to the run's group cap (<c>ToRefId</c>), and asks the model once per group
/// (<see cref="FormFiller"/>). Accepted forms become proposed additions with the run id; null and rejected answers are listed in <c>LemmaFormFillRunItems</c>. Resume skips the groups the run has answered already (they still count towards the group cap) and asks the others again. Stops before the group whose estimated cost or tokens would pass the run's caps.
/// </summary>
public sealed class FormFillRunExecutor
{
    public const int MaxConsecutiveFailures = 3;

    private readonly FormFillRepository _repository;
    private readonly FormFiller _filler;
    private readonly IAgentRunRepository _runs;
    private readonly IAgentModelClientFactory _clients;
    private readonly IAgentPromptProvider _prompts;
    private readonly AgentProfiles _profiles;
    private readonly IAiKeyResolver _keys;
    private readonly ILogger<FormFillRunExecutor> _logger;

    public FormFillRunExecutor(FormFillRepository repository, FormFiller filler, IAgentRunRepository runs, IAgentModelClientFactory clients, IAgentPromptProvider prompts,
        IAiKeyResolver keys, IConfiguration configuration, ILogger<FormFillRunExecutor> logger)
    {
        _repository = repository;
        _filler = filler;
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
            await _runs.SetRunStatusUnlessCancelledAsync(runId, AgentRunStatuses.Failed, "Interrupted by shutdown; resume continues with the groups not answered yet.", CancellationToken.None);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Form fill run {RunId} failed", runId);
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

        if (UnshackledWord.Application.Features.GrammarForms.Glosses.FormGlossSelection.Decode(run.BibleBookId) is not { } selection)
        {
            await _runs.SetRunStatusUnlessCancelledAsync(run.Id, AgentRunStatuses.Failed, $"BibleBookId {run.BibleBookId} is no form-fill selection.", CancellationToken.None);

            return;
        }

        var (key, keyError) = await AgentRunKey.ResolveAsync(_keys, _clients, profile, run, token: CancellationToken.None);

        if (key is null)
        {
            await _runs.SetRunStatusUnlessCancelledAsync(run.Id, AgentRunStatuses.Failed, keyError, CancellationToken.None);

            return;
        }

        var prompt = _prompts.GetVersion(AgentPromptProvider.FormFillLanguage, run.PromptVersion);

        if (!await _runs.SetRunStatusUnlessCancelledAsync(run.Id, AgentRunStatuses.Running, run.StatusNote, CancellationToken.None))
        {
            return;
        }

        var filter = await _repository.GetTableFilterAsync(run.Id, CancellationToken.None);
        var handled = await _repository.GetHandledGroupsAsync(run.Id, CancellationToken.None);
        var groups = await _repository.PlanAsync(selection, filter, Math.Max(1, run.ToRefId), run.IncludeConfirmed, handled: handled, token: stop);
        var prefixTokens = FormFillPackage.EstimateTokens(prompt.StaticPrefix);
        var tokens = run.InputTokens + run.OutputTokens;
        var cost = run.CostUsd;
        int proposed = 0, nulls = 0, rejected = 0, failed = 0, consecutiveFailures = 0;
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

            var inputTokens = prefixTokens + FormFillPackage.EstimatePackageTokens(group);
            var outputTokens = FormFillPackage.EstimateOutputTokens(group.Slots.Count);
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
                var result = await _filler.FillAsync(key.Client, profile, prompt, run, group, stop);
                tokens += result.Tokens;
                cost += result.Cost;
                consecutiveFailures = 0;
                await key.SucceededAsync(CancellationToken.None);

                foreach (var item in result.Items)
                {
                    if (item.IsProposed)
                    {
                        proposed++;
                        continue;
                    }

                    if (item.Kind == FormFillItemKind.Null)
                    {
                        nulls++;
                    }
                    else
                    {
                        rejected++;
                    }

                    await _repository.SetItemAsync(run.Id, item.LemmaKey, item.Code, item.Kind, item.Form, item.Reason, CancellationToken.None);
                }
            }
            catch (AgentModelException e)
            {
                var usedCost = profile.Cost(run.Model, e.InputTokens, e.CachedInputTokens, e.OutputTokens);
                await _runs.AddRunUsageAsync(run.Id, e.InputTokens, e.CachedInputTokens, e.OutputTokens, usedCost, CancellationToken.None);
                tokens += e.InputTokens + e.OutputTokens;
                cost += usedCost;
                failed += group.Slots.Count;
                consecutiveFailures++;
                _logger.LogWarning(e, "Form fill run {RunId}: {LemmaKey} failed ({Kind})", run.Id, group.LemmaKey, e.Kind);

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

        var summary = $"Proposed {proposed} forms in {groups.Count} lemma groups, {nulls} answered null, {rejected} rejected by the validator, {failed} not answered after failed calls.";
        await _runs.SetRunStatusUnlessCancelledAsync(run.Id, status, stopNote is null ? summary : $"{summary} {stopNote}", CancellationToken.None);
    }
}
