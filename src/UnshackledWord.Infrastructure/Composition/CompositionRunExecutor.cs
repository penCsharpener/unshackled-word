using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Domain.Models.Dbo.Composition;

namespace UnshackledWord.Infrastructure.Composition;

/// <summary>
/// The run loop of mode <c>composition</c> (roadmap 0034.9). Asks the model for the composition of the unchecked entries of the run's language and rank range in
/// batches of the run's batch size (<see cref="DefaultBatchSize"/> when unset), checks every answer with <see cref="CompositionAnswerValidator"/> (rejected rows are
/// asked once more with the problem listed, flagged rows are only reported) and writes the accepted ones as <c>proposed</c> check and link rows with source <c>ai</c>
/// and the run id. A confirmed row is never changed; an entry with a <c>human</c> set is never sent. Precision over coverage: an entry the model leaves out stays
/// unchecked. Resume selects again (rank range of the run, entries without a check row) and so asks only for what still has none.
/// </summary>
public sealed class CompositionRunExecutor
{
    /// <summary>Entries per model call when the run has no batch size of its own.</summary>
    public const int DefaultBatchSize = 25;

    /// <summary>Upper bound of the maintainer-set batch size.</summary>
    public const int MaxBatchSize = 200;

    public const int MaxConsecutiveFailures = 3;

    public static int EffectiveBatchSize(int? batchSize) => batchSize is >= 1 and <= MaxBatchSize ? batchSize.Value : DefaultBatchSize;

    private readonly CompositionRunRepository _repository;
    private readonly IAgentRunRepository _runs;
    private readonly IAgentModelClientFactory _clients;
    private readonly IAgentPromptProvider _prompts;
    private readonly AgentProfiles _profiles;
    private readonly IAiKeyResolver _keys;
    private readonly ILogger<CompositionRunExecutor> _logger;

    public CompositionRunExecutor(
        CompositionRunRepository repository,
        IAgentRunRepository runs,
        IAgentModelClientFactory clients,
        IAgentPromptProvider prompts,
        IAiKeyResolver keys,
        IConfiguration configuration,
        ILogger<CompositionRunExecutor> logger)
    {
        _repository = repository;
        _runs = runs;
        _clients = clients;
        _prompts = prompts;
        _keys = keys;
        _profiles = AgentProfiles.From(configuration);
        _logger = logger;
    }

    /// <summary>Rough token count of a text (4 characters per token); the same rule for the estimate and the cap check.</summary>
    public static long EstimateTokens(string text) => (text.Length + 3) / 4;

    /// <summary>Tokens of the user message of a batch: the real package JSON, so the estimate sees the candidates and the lexicon text.</summary>
    public static long EstimatePackageTokens(int languageId, IReadOnlyList<CompositionInput> batch) =>
        EstimateTokens(CompositionPrompt.UserMessage(CompositionPackage.Build(languageId, batch)));

    public static long EstimateOutputTokens(int entries) => entries * 60L;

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
            await _runs.SetRunStatusUnlessCancelledAsync(runId, AgentRunStatuses.Failed, "Interrupted by shutdown; resume continues with the entries without a check row.", CancellationToken.None);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Composition run {RunId} failed", runId);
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

        // Roadmap 0032.5: the key of run.KeyUserId (own or, for an Admin, the operator key), decrypted only here.
        var (key, keyError) = await AgentRunKey.ResolveAsync(_keys, _clients, profile, run, token: CancellationToken.None);

        if (key is null)
        {
            await _runs.SetRunStatusUnlessCancelledAsync(run.Id, AgentRunStatuses.Failed, keyError, CancellationToken.None);

            return;
        }

        var languageId = run.BibleBookId;
        var includeChecked = run.IncludeConfirmed;
        var prompt = _prompts.GetVersion(CompositionLanguage.PromptLanguage(languageId), run.PromptVersion);

        // The queued note (e.g. "Resumed by … (own key).") stays visible while the run works.
        if (!await _runs.SetRunStatusUnlessCancelledAsync(run.Id, AgentRunStatuses.Running, run.StatusNote, CancellationToken.None))
        {
            return;
        }

        var data = await _repository.LoadAsync(languageId, stop);
        var done = await _repository.GetProposedKeysAsync(run.Id, stop);
        var selected = CompositionBatchOrder.Select(data.Selectables, languageId, run.FromRefId, run.ToRefId, int.MaxValue, includeChecked)
            .Where(r => !done.Contains(r.Entry.Key))
            .ToList();
        var prefixTokens = EstimateTokens(prompt.StaticPrefix);
        var counts = new Counts();
        var tokens = run.InputTokens + run.OutputTokens;
        var cost = run.CostUsd;
        var consecutiveFailures = 0;
        var status = AgentRunStatuses.Completed;
        string? stopNote = null;

        foreach (var chunk in selected.Chunk(EffectiveBatchSize(run.BatchSize)))
        {
            stop.ThrowIfCancellationRequested();

            if (await _runs.GetRunStatusAsync(run.Id, CancellationToken.None) == AgentRunStatuses.Cancelled)
            {
                status = AgentRunStatuses.Cancelled;

                break;
            }

            var batch = await _repository.LoadInputsAsync(data, new CompositionInputRequest(chunk.Select(c => c.Entry.Key).ToList(), includeChecked), token: stop);
            var packageTokens = EstimatePackageTokens(languageId, batch);
            var batchTokens = prefixTokens + packageTokens + EstimateOutputTokens(batch.Count);
            var batchCost = profile.Cost(run.Model, prefixTokens + packageTokens, 0, EstimateOutputTokens(batch.Count));

            if ((run.MaxTokens is { } maxTokens && tokens + batchTokens > maxTokens) || (run.MaxCostUsd is { } maxCost && cost + batchCost > maxCost))
            {
                status = AgentRunStatuses.BudgetExceeded;
                stopNote = $"Stopped before the batch from rank {chunk[0].Rank}: the next call would exceed a cap. Raise the cap and resume to continue.";

                break;
            }

            // Roadmap 0032.6: key removed or Admin role gone → stop (resumable); key replaced → go on with the new one.
            if (await key.CheckAsync(CancellationToken.None) is { } keyNote)
            {
                status = AgentRunStatuses.Failed;
                stopNote = keyNote;

                break;
            }

            try
            {
                var used = await AskAsync(run, profile, key.Client, prompt, data, batch, includeChecked, counts, stop);
                tokens += used.Tokens;
                cost += used.Cost;
                consecutiveFailures = 0;
                await key.SucceededAsync(CancellationToken.None);
            }
            catch (AgentModelException e)
            {
                var used = (Tokens: e.InputTokens + e.OutputTokens, Cost: profile.Cost(run.Model, e.InputTokens, e.CachedInputTokens, e.OutputTokens));
                await _runs.AddRunUsageAsync(run.Id, e.InputTokens, e.CachedInputTokens, e.OutputTokens, used.Cost, CancellationToken.None);
                tokens += used.Tokens;
                cost += used.Cost;
                counts.Failed += batch.Count;
                consecutiveFailures++;
                _logger.LogWarning(e, "Composition run {RunId}: batch from rank {Rank} failed ({Kind})", run.Id, chunk[0].Rank, e.Kind);

                if (e.Kind is AgentModelErrorKind.Auth)
                {
                    status = AgentRunStatuses.Failed;
                    stopNote = $"Stopped at rank {chunk[0].Rank}: {await key.RejectedAsync(e, CancellationToken.None)}";

                    break;
                }

                if (e.Kind is AgentModelErrorKind.BadRequest || consecutiveFailures >= MaxConsecutiveFailures)
                {
                    status = AgentRunStatuses.Failed;
                    stopNote = $"Stopped at rank {chunk[0].Rank}: {e.Kind}: {e.Message}";

                    break;
                }
            }
        }

        await _runs.SetRunStatusUnlessCancelledAsync(run.Id, status, $"{counts.Summary()}{(stopNote is null ? string.Empty : " " + stopNote)}", CancellationToken.None);
    }

    /// <summary>
    /// One batch. Rows the validator rejects are asked once more in a second call (only those entries, with the problem); rows the model leaves out
    /// count as unsure and stay unchecked. Returns the tokens and cost of all calls.
    /// </summary>
    private async Task<(long Tokens, decimal Cost)> AskAsync(AgentRunRecord run, AgentProfile profile, IAgentModelClient client, AgentPrompt prompt, CompositionRunData data, IReadOnlyList<CompositionInput> batch, bool includeChecked, Counts counts, CancellationToken stop)
    {
        var languageId = run.BibleBookId;
        var pending = batch.ToList();
        var originals = batch.ToDictionary(e => e.Key, StringComparer.Ordinal);
        long tokens = 0;
        decimal cost = 0;

        for (var attempt = 0; attempt <= 1 && pending.Count > 0; attempt++)
        {
            var result = await client.CompleteAsync(new AgentModelRequest
            {
                Model = run.Model,
                StaticPrefix = prompt.StaticPrefix,
                PackageJson = CompositionPrompt.UserMessage(CompositionPackage.Build(languageId, pending)),
                JsonSchema = AgentAnswerSchema.CompositionJson,
                MaxOutputTokens = profile.MaxOutputTokens,
            }, stop);

            var callCost = profile.Cost(run.Model, result.InputTokens, result.CachedInputTokens, result.OutputTokens);
            await _runs.AddRunUsageAsync(run.Id, result.InputTokens, result.CachedInputTokens, result.OutputTokens, callCost, CancellationToken.None);
            tokens += result.InputTokens + result.OutputTokens;
            cost += callCost;

            IReadOnlyList<CompositionAnswerRow> rows;

            try
            {
                rows = CompositionAnswerParser.Parse(result.Json, pending.Select(p => p.Key).ToList()).Rows;
            }
            catch (JsonException)
            {
                rows = [];
            }

            var answered = rows.Select(r => r.Key).ToHashSet(StringComparer.Ordinal);
            var rejected = new Dictionary<string, string>(StringComparer.Ordinal);

            if (attempt == 0)
            {
                counts.Unsure += pending.Count(p => !answered.Contains(p.Key));
            }

            foreach (var row in rows)
            {
                var entry = originals[row.Key];
                var verdict = CompositionAnswerValidator.Check(entry, row, data.Validation);

                switch (verdict.Kind)
                {
                    case CompositionVerdictKind.Dropped:
                        counts.Dropped++;

                        break;
                    case CompositionVerdictKind.Rejected:
                        rejected[row.Key] = verdict.Reason!;

                        break;
                    case CompositionVerdictKind.Flagged:
                        counts.Flagged++;
                        await _repository.SetItemAsync(run.Id, entry.Key, "flagged", verdict.Reason!, Describe(row), CancellationToken.None);

                        break;
                    default:
                        await WriteAsync(run, entry, verdict.Plan!, includeChecked, counts);

                        break;
                }
            }

            if (attempt == 1 || rejected.Count == 0)
            {
                foreach (var (key, reason) in rejected)
                {
                    counts.Rejected++;
                    await _repository.SetItemAsync(run.Id, key, "rejected", reason, Describe(rows.First(r => r.Key == key)), CancellationToken.None);
                }

                // asked again because of a broken rule, but the second answer left the entry out: the first problem still belongs in the report
                foreach (var entry in pending.Where(p => attempt == 1 && !answered.Contains(p.Key)))
                {
                    counts.Rejected++;
                    await _repository.SetItemAsync(run.Id, entry.Key, "rejected", entry.Problem ?? "No valid answer after the second call.", null, CancellationToken.None);
                }

                break;
            }

            pending = pending.Where(p => rejected.ContainsKey(p.Key)).Select(p => originals[p.Key] with { Problem = rejected[p.Key] }).ToList();
        }

        return (tokens, cost);
    }

    private async Task WriteAsync(AgentRunRecord run, CompositionInput entry, CompositionPlan plan, bool includeChecked, Counts counts)
    {
        var status = await _repository.WriteProposalAsync(run.Id, run.AiUserId, entry.Key, plan, includeChecked, CancellationToken.None);

        if (status == CompositionWriteStatus.Skipped)
        {
            counts.Dropped++;

            return;
        }

        counts.Count(plan.Outcome);
        await _repository.ClearItemAsync(run.Id, entry.Key, CancellationToken.None);
    }

    /// <summary>The answer as short text for the report, e.g. <c>links: prefix ἀ- + stem G1342</c>.</summary>
    public static string Describe(CompositionAnswerRow row) =>
        row.Parts.Count == 0
            ? row.Outcome
            : $"{row.Outcome}: " + string.Join(" + ", row.Parts.OrderBy(p => p.Position ?? int.MaxValue).Select(p => $"{p.Kind} {p.Key ?? p.Form}{(p.Hedged ? " (hedged)" : string.Empty)}"));

    private sealed class Counts
    {
        public int Links;
        public int Primitive;
        public int Foreign;
        public int Unknown;
        public int Rejected;
        public int Flagged;
        public int Dropped;
        public int Unsure;
        public int Failed;

        public void Count(string outcome)
        {
            switch (outcome)
            {
                case StrongsComposition.Links:
                    Links++;

                    break;
                case StrongsComposition.Primitive:
                    Primitive++;

                    break;
                case StrongsComposition.Foreign:
                    Foreign++;

                    break;
                default:
                    Unknown++;

                    break;
            }
        }

        public string Summary() =>
            $"Proposed {Links + Primitive + Foreign + Unknown} sets ({Links} with parts, {Primitive} primitive, {Foreign} foreign, {Unknown} unknown); {Rejected} rejected by the validator, {Flagged} flagged, {Unsure} left out by the model, {Dropped} skipped (human set, unchanged or already checked), {Failed} not answered after failed calls.";
    }
}
