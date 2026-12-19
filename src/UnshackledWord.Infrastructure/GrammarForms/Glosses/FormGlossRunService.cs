using Microsoft.Extensions.Configuration;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.GrammarForms.Glosses;
using UnshackledWord.Application.Features.RuntimeSettings;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.GrammarForms.Glosses;

public enum FormGlossOutcome
{
    Ok,
    BadRequest,
    NotFound,
}

public sealed class FormGlossEstimateResult
{
    public FormGlossOutcome Outcome { get; init; }
    public string? Error { get; init; }
    public FormGlossRunEstimateResponse? Estimate { get; init; }
}

public sealed class FormGlossStartResult
{
    public FormGlossOutcome Outcome { get; init; }
    public string? Error { get; init; }
    public int RunId { get; init; }
}

/// <summary>
/// Estimate and start of a <c>form-gloss</c> run (roadmap 0037.7): selects lemma groups by language and part of speech, most frequent first, whose codes have no
/// proposed or confirmed gloss (<see cref="FormGlossRunExecutor"/> does the work). An <c>AgentRuns</c> row of mode <c>form-gloss</c>, so key, caps (the admin
/// token cap <c>AgentMaxTokensPerRun</c> through <see cref="IAgentRunCaps"/>), cost, status, cancel and resume are the ones of every run.
/// </summary>
public sealed class FormGlossRunService
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 500;

    private readonly FormGlossRepository _repository;
    private readonly IAgentRunRepository _runs;
    private readonly IAgentStoreRepository _store;
    private readonly IAgentPromptProvider _prompts;
    private readonly IAiKeyResolver _keys;
    private readonly AgentProfiles _profiles;
    private readonly IAgentRunCaps _caps;

    public FormGlossRunService(FormGlossRepository repository, IAgentRunRepository runs, IAgentStoreRepository store, IAgentPromptProvider prompts, IAiKeyResolver keys,
        IAgentRunCaps caps, IConfiguration configuration)
    {
        _repository = repository;
        _runs = runs;
        _store = store;
        _prompts = prompts;
        _keys = keys;
        _caps = caps;
        _profiles = AgentProfiles.From(configuration);
    }

    public static int EffectiveLimit(int? limit) => limit ?? DefaultLimit;

    public async Task<FormGlossEstimateResult> EstimateAsync(FormGlossRunRangeRequest request, int? userId = null, CancellationToken token = default)
    {
        var plan = await PlanAsync(request, token);

        if (plan.Error is not null)
        {
            return new FormGlossEstimateResult { Outcome = plan.Outcome, Error = plan.Error };
        }

        var estimate = plan.ToEstimate(null, null);

        if (userId is { } caller && (await _keys.CheckAsync(caller, plan.Profile!, plan.Model!, token)).Error is { } keyProblem)
        {
            estimate.Warnings.Add(keyProblem);
        }

        return new FormGlossEstimateResult { Outcome = FormGlossOutcome.Ok, Estimate = estimate };
    }

    public async Task<FormGlossStartResult> CreateRunAsync(StartFormGlossRunRequest request, int userId, CancellationToken token = default)
    {
        if (request.MaxTokens is <= 0 || request.MaxCostUsd is <= 0)
        {
            return new FormGlossStartResult { Outcome = FormGlossOutcome.BadRequest, Error = "maxTokens and maxCostUsd must be positive." };
        }

        var plan = await PlanAsync(request, token);

        if (plan.Error is not null)
        {
            return new FormGlossStartResult { Outcome = plan.Outcome, Error = plan.Error };
        }

        var key = await _keys.CheckAsync(userId, plan.Profile!, plan.Model!, token);

        if (!key.CanRun)
        {
            return new FormGlossStartResult { Outcome = FormGlossOutcome.BadRequest, Error = key.Error };
        }

        var maxTokens = await _caps.MaxTokensAsync(plan.Profile!, plan.Model!, request.MaxTokens, token);
        var maxCost = request.MaxCostUsd ?? plan.Profile!.EffectiveMaxCost(plan.Model!);
        var estimate = plan.ToEstimate(maxTokens, maxCost);

        var runId = await _store.CreateRunAsync(new AgentRunInsert
        {
            CreatedByUserId = userId,
            AiUserId = await _runs.GetOrCreateAiUserAsync(plan.Model!, token),
            KeyUserId = key.KeyUserId,
            KeySource = key.KeySource,
            Profile = plan.Profile!.Name,
            Model = plan.Model!,
            PromptVersion = plan.Prompt!.Version,
            BibleBookId = plan.Selection!.Encode(),
            FromRefId = 1,
            ToRefId = EffectiveLimit(request.Limit),
            Mode = AgentModes.FormGloss,
            Status = AgentRunStatuses.Queued,
            EstimatedTokens = estimate.EstimatedInputTokens + estimate.EstimatedOutputTokens,
            EstimatedCostUsd = estimate.EstimatedCostUsd,
            MaxTokens = maxTokens,
            MaxCostUsd = maxCost,
            IncludeConfirmed = request.IncludeRejected,
        }, token);

        return new FormGlossStartResult { Outcome = FormGlossOutcome.Ok, RunId = runId };
    }

    private async Task<Plan> PlanAsync(FormGlossRunRangeRequest request, CancellationToken token)
    {
        if (request.Limit is < 1 or > MaxLimit)
        {
            return Plan.Fail(FormGlossOutcome.BadRequest, $"limit must be 1..{MaxLimit}.");
        }

        if (FormGlossSelection.TryCreate(request.Language, request.PartOfSpeech, out var selectionError) is not { } selection)
        {
            return Plan.Fail(FormGlossOutcome.BadRequest, selectionError!);
        }

        if (_profiles.Find(request.Profile) is not { } profile)
        {
            return Plan.Fail(FormGlossOutcome.BadRequest, $"Profile '{request.Profile}' is not configured (AgentMapping:Profiles).");
        }

        AgentPrompt prompt;

        try
        {
            prompt = _prompts.Get(AgentPromptProvider.FormGlossLanguage);
        }
        catch (FileNotFoundException e)
        {
            return Plan.Fail(FormGlossOutcome.BadRequest, e.Message);
        }

        var groups = await _repository.PlanAsync(selection, EffectiveLimit(request.Limit), request.IncludeRejected, token: token);

        if (groups.Count == 0)
        {
            return Plan.Fail(FormGlossOutcome.NotFound, "No lemma group with codes without gloss is left (or every open code was rejected by a former run; set includeRejected).");
        }

        return new Plan
        {
            Selection = selection,
            Profile = profile,
            Model = string.IsNullOrWhiteSpace(request.Model) ? profile.Model : request.Model.Trim(),
            Prompt = prompt,
            Groups = groups,
        };
    }

    private sealed class Plan
    {
        public FormGlossOutcome Outcome { get; init; }
        public string? Error { get; init; }
        public FormGlossSelection? Selection { get; init; }
        public AgentProfile? Profile { get; init; }
        public string? Model { get; init; }
        public AgentPrompt? Prompt { get; init; }
        public IReadOnlyList<FormGlossGroupPlan>? Groups { get; init; }

        public static Plan Fail(FormGlossOutcome outcome, string error) => new() { Outcome = outcome, Error = error };

        public FormGlossRunEstimateResponse ToEstimate(long? maxTokens, decimal? maxCost)
        {
            var prefixTokens = FormGlossPackage.EstimateTokens(Prompt!.StaticPrefix);
            long input = 0, cached = 0, output = 0;

            for (var i = 0; i < Groups!.Count; i++)
            {
                input += prefixTokens + FormGlossPackage.EstimatePackageTokens(Groups[i]);
                cached += i == 0 ? 0 : prefixTokens;
                output += FormGlossPackage.EstimateOutputTokens(Groups[i].Codes.Count);
            }

            input = (long)Math.Ceiling(input * AgentRunBudget.RetryMargin);
            cached = (long)Math.Ceiling(cached * AgentRunBudget.RetryMargin);
            output = (long)Math.Ceiling(output * AgentRunBudget.RetryMargin);

            var response = new FormGlossRunEstimateResponse
            {
                Profile = Profile!.Name,
                Model = Model!,
                PromptVersion = Prompt.Version,
                Groups = Groups.Count,
                Codes = Groups.Sum(g => g.Codes.Count),
                EstimatedInputTokens = input,
                EstimatedOutputTokens = output,
                EstimatedCostUsd = Math.Round(Profile.Cost(Model!, input, cached, output), 4),
            };

            if ((maxTokens is { } t && input + output > t) || (maxCost is { } c && response.EstimatedCostUsd > c))
            {
                response.Warnings.Add("The estimate is above a cap: the run stops with budget-exceeded before the lemma group that would pass it; raise the cap and resume to continue.");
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
