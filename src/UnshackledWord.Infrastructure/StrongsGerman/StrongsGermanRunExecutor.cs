using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.StrongsGerman;

namespace UnshackledWord.Infrastructure.StrongsGerman;

/// <summary>
/// The run loop of mode <c>strongs-german</c> (roadmap 0036.2): selects the entries without German text, most frequent first, up to the run's entry cap (<c>ToRefId</c>),
/// and asks the model once per entry for its lexicon text and dictionary parts (<see cref="StrongsGermanTranslator"/>). Accepted answers become proposals with the run
/// id; rejected texts are listed in <c>StrongsGermanRunItems</c> and not asked again by later runs. Resume selects again (only texts without a row are asked, a rejected
/// entry only with <c>IncludeConfirmed</c> = includeRejected). Stops before the entry whose estimated cost or tokens would pass the run's caps.
/// </summary>
public sealed class StrongsGermanRunExecutor
{
    public const int MaxConsecutiveFailures = 3;

    private readonly StrongsGermanRunRepository _repository;
    private readonly StrongsGermanTranslator _translator;
    private readonly IAgentRunRepository _runs;
    private readonly IAgentModelClientFactory _clients;
    private readonly IAgentPromptProvider _prompts;
    private readonly AgentProfiles _profiles;
    private readonly IAiKeyResolver _keys;
    private readonly ILogger<StrongsGermanRunExecutor> _logger;

    public StrongsGermanRunExecutor(StrongsGermanRunRepository repository, StrongsGermanTranslator translator, IAgentRunRepository runs, IAgentModelClientFactory clients,
        IAgentPromptProvider prompts, IAiKeyResolver keys, IConfiguration configuration, ILogger<StrongsGermanRunExecutor> logger)
    {
        _repository = repository;
        _translator = translator;
        _runs = runs;
        _clients = clients;
        _prompts = prompts;
        _keys = keys;
        _profiles = AgentProfiles.From(configuration);
        _logger = logger;
    }

    /// <summary>Tokens of the user message of an entry: the real package, so the estimate sees the texts.</summary>
    public static long EstimatePackageTokens(StrongsGermanEntryPlan plan) =>
        StrongsGermanPackage.EstimateTokens(StrongsGermanPackage.UserMessage(StrongsGermanPackage.Build(plan.Key, plan.Sources.Select(s => (s, (string?)null)))));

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
            await _runs.SetRunStatusUnlessCancelledAsync(runId, AgentRunStatuses.Failed, "Interrupted by shutdown; resume continues with the entries without German text.", CancellationToken.None);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Strong's German run {RunId} failed", runId);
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

        var (key, keyError) = await AgentRunKey.ResolveAsync(_keys, _clients, profile, run, token: CancellationToken.None);

        if (key is null)
        {
            await _runs.SetRunStatusUnlessCancelledAsync(run.Id, AgentRunStatuses.Failed, keyError, CancellationToken.None);

            return;
        }

        var prompt = _prompts.GetVersion(AgentPromptProvider.StrongsGermanLanguage, run.PromptVersion);

        if (!await _runs.SetRunStatusUnlessCancelledAsync(run.Id, AgentRunStatuses.Running, run.StatusNote, CancellationToken.None))
        {
            return;
        }

        var plans = StrongsGermanBatch.Plan(await _repository.SelectCandidatesAsync(Math.Max(1, run.ToRefId), run.IncludeConfirmed, stop));
        var prefixTokens = StrongsGermanPackage.EstimateTokens(prompt.StaticPrefix);
        var tokens = run.InputTokens + run.OutputTokens;
        var cost = run.CostUsd;
        int proposed = 0, rejected = 0, failed = 0, consecutiveFailures = 0;
        var status = AgentRunStatuses.Completed;
        string? stopNote = null;

        foreach (var plan in plans)
        {
            stop.ThrowIfCancellationRequested();

            if (await _runs.GetRunStatusAsync(run.Id, CancellationToken.None) == AgentRunStatuses.Cancelled)
            {
                status = AgentRunStatuses.Cancelled;

                break;
            }

            foreach (var skip in plan.Skipped)
            {
                rejected++;
                await _repository.SetItemAsync(run.Id, plan.Key, skip.Kind, skip.Reason, CancellationToken.None);
            }

            if (plan.Sources.Count == 0)
            {
                continue;
            }

            var inputTokens = prefixTokens + EstimatePackageTokens(plan);
            var outputTokens = StrongsGermanPackage.EstimateOutputTokens(plan.Sources);
            var entryCost = profile.Cost(run.Model, inputTokens, 0, outputTokens);

            if ((run.MaxTokens is { } maxTokens && tokens + inputTokens + outputTokens > maxTokens) || (run.MaxCostUsd is { } maxCost && cost + entryCost > maxCost))
            {
                status = AgentRunStatuses.BudgetExceeded;
                stopNote = $"Stopped before {plan.Key}: the next call would exceed a cap. Raise the cap and resume to continue.";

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
                var result = await _translator.TranslateAsync(key.Client, profile, prompt, run, plan.Key, plan.Sources, stop);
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
                        await _repository.SetItemAsync(run.Id, plan.Key, item.Kind, item.Reason ?? "Rejected.", CancellationToken.None);
                    }
                }
            }
            catch (AgentModelException e)
            {
                var used = (Tokens: e.InputTokens + e.OutputTokens, Cost: profile.Cost(run.Model, e.InputTokens, e.CachedInputTokens, e.OutputTokens));
                await _runs.AddRunUsageAsync(run.Id, e.InputTokens, e.CachedInputTokens, e.OutputTokens, used.Cost, CancellationToken.None);
                tokens += used.Tokens;
                cost += used.Cost;
                failed += plan.Sources.Count;
                consecutiveFailures++;
                _logger.LogWarning(e, "Strong's German run {RunId}: {Key} failed ({Kind})", run.Id, plan.Key, e.Kind);

                if (e.Kind is AgentModelErrorKind.Auth)
                {
                    status = AgentRunStatuses.Failed;
                    stopNote = $"Stopped at {plan.Key}: {await key.RejectedAsync(e, CancellationToken.None)}";

                    break;
                }

                if (e.Kind is AgentModelErrorKind.BadRequest || consecutiveFailures >= MaxConsecutiveFailures)
                {
                    status = AgentRunStatuses.Failed;
                    stopNote = $"Stopped at {plan.Key}: {e.Kind}: {e.Message}";

                    break;
                }
            }
        }

        var summary = $"Proposed {proposed} texts, {rejected} rejected by the validator, {failed} not answered after failed calls.";
        await _runs.SetRunStatusUnlessCancelledAsync(run.Id, status, stopNote is null ? summary : $"{summary} {stopNote}", CancellationToken.None);
    }
}
