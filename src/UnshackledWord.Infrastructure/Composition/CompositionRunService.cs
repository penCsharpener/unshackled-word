using Microsoft.Extensions.Configuration;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.RuntimeSettings;
using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Composition;

public sealed class CompositionRunEstimateResult
{
    public AgentRunPrepareOutcome Outcome { get; init; }
    public string? Error { get; init; }
    public CompositionRunEstimateResponse? Estimate { get; init; }
}

/// <summary>
/// Estimate and start of a word composition agent run (roadmap 0034.9). The run is an <c>AgentRuns</c> row of mode <c>composition</c> (BibleBookId = lexicon
/// language id, From/ToRefId = rank range, IncludeConfirmed = option "Geprüfte erneut prüfen"), so status, cancel, resume, caps and totals are the ones of the
/// agent runs; <see cref="CompositionRunExecutor"/> does the work.
/// </summary>
public sealed class CompositionRunService
{
    public const int MaxLimit = 2000;

    public static int EffectiveLimit(int? limit) => limit ?? MaxLimit;

    private readonly CompositionRunRepository _repository;
    private readonly IAgentRunRepository _runs;
    private readonly IAgentStoreRepository _store;
    private readonly IAgentPromptProvider _prompts;
    private readonly AgentProfiles _profiles;
    private readonly IAgentRunCaps _caps;
    private readonly IAiKeyResolver _keys;

    public CompositionRunService(CompositionRunRepository repository, IAgentRunRepository runs, IAgentStoreRepository store, IAgentPromptProvider prompts, IAiKeyResolver keys, IAgentRunCaps caps, IConfiguration configuration)
    {
        _repository = repository;
        _runs = runs;
        _store = store;
        _prompts = prompts;
        _keys = keys;
        _profiles = AgentProfiles.From(configuration);
        _caps = caps;
    }

    /// <summary>The lexicon language id of a request language (<c>greek</c>, <c>hebrew</c>, <c>aramaic</c>); null for anything else.</summary>
    public static int? LanguageId(string? language) => language?.Trim().ToLowerInvariant() switch
    {
        "greek" => CompositionLanguage.Greek,
        "hebrew" => CompositionLanguage.Hebrew,
        "aramaic" => CompositionLanguage.Aramaic,
        _ => null,
    };

    public static string LanguageName(int languageId) => languageId switch
    {
        CompositionLanguage.Greek => "greek",
        CompositionLanguage.Aramaic => "aramaic",
        _ => "hebrew",
    };

    public async Task<CompositionRunEstimateResult> EstimateAsync(CompositionRunRangeRequest request, long? maxTokens = null, decimal? maxCost = null, int? userId = null, CancellationToken token = default)
    {
        var plan = await PlanAsync(request, token);

        if (plan.Error is not null)
        {
            return new CompositionRunEstimateResult { Outcome = plan.Outcome, Error = plan.Error };
        }

        var estimate = plan.ToEstimate(maxTokens, maxCost);

        // Roadmap 0032.5: a missing or broken key of the caller is a warning here, an error on start.
        if (userId is { } caller && (await _keys.CheckAsync(caller, plan.Profile!, plan.Model!, token)).Error is { } keyProblem)
        {
            estimate.Warnings.Add(keyProblem);
        }

        return new CompositionRunEstimateResult { Outcome = AgentRunPrepareOutcome.Ok, Estimate = estimate };
    }

    public async Task<AgentRunPrepareResult> CreateRunAsync(StartCompositionRunRequest request, int userId, CancellationToken token = default)
    {
        var plan = await PlanAsync(request, token);

        if (plan.Error is not null)
        {
            return new AgentRunPrepareResult { Outcome = plan.Outcome, Error = plan.Error };
        }

        var key = await _keys.CheckAsync(userId, plan.Profile!, plan.Model!, token);

        if (!key.CanRun)
        {
            return new AgentRunPrepareResult { Outcome = AgentRunPrepareOutcome.BadRequest, Error = key.Error };
        }

        if (request.MaxTokens is <= 0 || request.MaxCostUsd is <= 0)
        {
            return new AgentRunPrepareResult { Outcome = AgentRunPrepareOutcome.BadRequest, Error = "maxTokens and maxCostUsd must be positive." };
        }

        var maxTokens = await _caps.MaxTokensAsync(plan.Profile!, plan.Model!, request.MaxTokens, token);
        var maxCost = request.MaxCostUsd ?? plan.Profile!.EffectiveMaxCost(plan.Model!);
        var estimate = plan.ToEstimate(maxTokens, maxCost);
        var aiUserId = await _runs.GetOrCreateAiUserAsync(plan.Model!, token);

        var runId = await _store.CreateRunAsync(new AgentRunInsert
        {
            CreatedByUserId = userId,
            AiUserId = aiUserId,
            KeyUserId = key.KeyUserId,
            KeySource = key.KeySource,
            Profile = plan.Profile.Name,
            Model = plan.Model!,
            PromptVersion = plan.Prompt!.Version,
            BibleBookId = plan.LanguageId,
            FromRefId = plan.Selected![0].Rank,
            ToRefId = plan.Selected[^1].Rank,
            Mode = AgentModes.Composition,
            Status = AgentRunStatuses.Queued,
            EstimatedTokens = estimate.EstimatedInputTokens + estimate.EstimatedOutputTokens,
            EstimatedCostUsd = estimate.EstimatedCostUsd,
            MaxTokens = maxTokens,
            MaxCostUsd = maxCost,
            BatchSize = plan.BatchSize,
            IncludeConfirmed = request.IncludeChecked,
        }, token);

        return new AgentRunPrepareResult { Outcome = AgentRunPrepareOutcome.Ok, RunId = runId };
    }

    private async Task<Plan> PlanAsync(CompositionRunRangeRequest request, CancellationToken token)
    {
        if (LanguageId(request.Language) is not { } languageId)
        {
            return Plan.Fail(AgentRunPrepareOutcome.BadRequest, "language must be greek, hebrew or aramaic.");
        }

        if (request.FromRank < 1 || request.ToRank is { } to && to < request.FromRank)
        {
            return Plan.Fail(AgentRunPrepareOutcome.BadRequest, "fromRank must be at least 1 and toRank not below it.");
        }

        if (request.Limit is < 1 or > MaxLimit)
        {
            return Plan.Fail(AgentRunPrepareOutcome.BadRequest, $"limit must be 1..{MaxLimit}.");
        }

        if (request.BatchSize is < 1 or > CompositionRunExecutor.MaxBatchSize)
        {
            return Plan.Fail(AgentRunPrepareOutcome.BadRequest, $"batchSize must be 1..{CompositionRunExecutor.MaxBatchSize}.");
        }

        if (_profiles.Find(request.Profile) is not { } profile)
        {
            return Plan.Fail(AgentRunPrepareOutcome.BadRequest, $"Profile '{request.Profile}' is not configured (AgentMapping:Profiles).");
        }

        var model = string.IsNullOrWhiteSpace(request.Model) ? profile.Model : request.Model.Trim();
        AgentPrompt prompt;

        try
        {
            prompt = _prompts.Get(CompositionLanguage.PromptLanguage(languageId));
        }
        catch (FileNotFoundException e)
        {
            return Plan.Fail(AgentRunPrepareOutcome.BadRequest, e.Message);
        }

        var data = await _repository.LoadAsync(languageId, token);
        var selected = CompositionBatchOrder.Select(data.Selectables, languageId, request.FromRank, request.ToRank, EffectiveLimit(request.Limit), request.IncludeChecked);

        if (selected.Count == 0)
        {
            return Plan.Fail(AgentRunPrepareOutcome.NotFound, request.IncludeChecked
                ? "No entry of the range can be asked (proper names are left out and every row of the range has a human set, or the range is empty)."
                : "No entry of the range is unchecked (every entry has a check row, or the range is empty).");
        }

        var inputs = await _repository.LoadInputsAsync(data, new CompositionInputRequest(selected.Select(s => s.Entry.Key).ToList(), request.IncludeChecked), token: token);

        return new Plan
        {
            Profile = profile,
            Model = model,
            Prompt = prompt,
            LanguageId = languageId,
            Selected = selected,
            Inputs = inputs,
            BatchSize = request.BatchSize,
            CutAtMaxLimit = request.Limit is null && selected.Count == MaxLimit,
        };
    }

    private sealed class Plan
    {
        public AgentRunPrepareOutcome Outcome { get; init; }
        public string? Error { get; init; }
        public AgentProfile? Profile { get; init; }
        public string? Model { get; init; }
        public AgentPrompt? Prompt { get; init; }
        public int LanguageId { get; init; }
        public IReadOnlyList<CompositionRanked>? Selected { get; init; }
        public IReadOnlyList<CompositionInput>? Inputs { get; init; }

        public int? BatchSize { get; init; }
        public bool CutAtMaxLimit { get; init; }

        public static Plan Fail(AgentRunPrepareOutcome outcome, string error) => new() { Outcome = outcome, Error = error };

        public CompositionRunEstimateResponse ToEstimate(long? maxTokens, decimal? maxCost)
        {
            var prefixTokens = CompositionRunExecutor.EstimateTokens(Prompt!.StaticPrefix);
            var batchSize = CompositionRunExecutor.EffectiveBatchSize(BatchSize);
            var batches = (Inputs!.Count + batchSize - 1) / batchSize;
            long input = 0, cached = 0, output = 0;

            for (var b = 0; b < batches; b++)
            {
                var batch = Inputs.Skip(b * batchSize).Take(batchSize).ToList();
                input += prefixTokens + CompositionRunExecutor.EstimatePackageTokens(LanguageId, batch);
                cached += b == 0 ? 0 : prefixTokens;
                output += CompositionRunExecutor.EstimateOutputTokens(batch.Count);
            }

            input = (long)Math.Ceiling(input * AgentRunBudget.RetryMargin);
            cached = (long)Math.Ceiling(cached * AgentRunBudget.RetryMargin);
            output = (long)Math.Ceiling(output * AgentRunBudget.RetryMargin);

            var response = new CompositionRunEstimateResponse
            {
                Language = LanguageName(LanguageId),
                Profile = Profile!.Name,
                Model = Model!,
                PromptVersion = Prompt.Version,
                Entries = Selected!.Count,
                Batches = batches,
                BatchSize = batchSize,
                FromRank = Selected[0].Rank,
                ToRank = Selected[^1].Rank,
                EstimatedInputTokens = input,
                EstimatedOutputTokens = output,
                EstimatedCostUsd = Math.Round(Profile.Cost(Model!, input, cached, output), 4),
            };

            if (CutAtMaxLimit)
            {
                response.Warnings.Add($"The range has more than {MaxLimit} entries: this run ends at rank {response.ToRank}; start another run from rank {response.ToRank + 1} for the rest.");
            }

            if ((maxTokens is { } t && input + output > t) || (maxCost is { } c && response.EstimatedCostUsd > c))
            {
                response.Warnings.Add("The estimate is above a cap: the run stops with budget-exceeded before the batch that would pass it; raise the cap and resume to continue.");
            }

            var settings = Profile.ModelSettings(Model!);

            if (settings.InputPricePerMillion == 0 && settings.OutputPricePerMillion == 0)
            {
                response.Warnings.Add($"No prices configured for model '{Model}' (AgentMapping:Profiles:{Profile.Name}:Models); the cost shows as 0.");
            }

            return response;
        }
    }
}
