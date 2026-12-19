using Microsoft.Extensions.Configuration;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.GrammarForms.FormFill;
using UnshackledWord.Application.Features.RuntimeSettings;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.GrammarForms.FormFill;

public enum FormFillOutcomeKind
{
    Ok,
    BadRequest,
    NotFound,
}

public sealed class FormFillEstimateResult
{
    public FormFillOutcomeKind Outcome { get; init; }
    public string? Error { get; init; }
    public FormFillRunEstimateResponse? Estimate { get; init; }
}

public sealed class FormFillStartResult
{
    public FormFillOutcomeKind Outcome { get; init; }
    public string? Error { get; init; }
    public int RunId { get; init; }
}

/// <summary>
/// Estimate and start of a <c>form-fill</c> run (roadmap 0037.11): selects lemma groups by language, part of speech and table filter, most frequent first, with empty slots (no form, no addition) (<see cref="FormFillRunExecutor"/> does the work). An <c>AgentRuns</c> row of mode <c>form-fill</c>, so key, caps (the admin
/// token cap <c>AgentMaxTokensPerRun</c> through <see cref="IAgentRunCaps"/>), cost, status, cancel and resume are the ones of every run.
/// </summary>
public sealed class FormFillRunService
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 500;

    private readonly FormFillRepository _repository;
    private readonly IAgentRunRepository _runs;
    private readonly IAgentStoreRepository _store;
    private readonly IAgentPromptProvider _prompts;
    private readonly IAiKeyResolver _keys;
    private readonly AgentProfiles _profiles;
    private readonly IAgentRunCaps _caps;

    public FormFillRunService(FormFillRepository repository, IAgentRunRepository runs, IAgentStoreRepository store, IAgentPromptProvider prompts, IAiKeyResolver keys,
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

    public async Task<FormFillEstimateResult> EstimateAsync(FormFillRunRangeRequest request, int? userId = null, CancellationToken token = default)
    {
        var plan = await PlanAsync(request, token);

        if (plan.Error is not null)
        {
            return new FormFillEstimateResult { Outcome = plan.Outcome, Error = plan.Error };
        }

        var estimate = plan.ToEstimate(null, null);

        if (userId is { } caller && (await _keys.CheckAsync(caller, plan.Profile!, plan.Model!, token)).Error is { } keyProblem)
        {
            estimate.Warnings.Add(keyProblem);
        }

        return new FormFillEstimateResult { Outcome = FormFillOutcomeKind.Ok, Estimate = estimate };
    }

    public async Task<FormFillStartResult> CreateRunAsync(StartFormFillRunRequest request, int userId, CancellationToken token = default)
    {
        if (request.MaxTokens is <= 0 || request.MaxCostUsd is <= 0)
        {
            return new FormFillStartResult { Outcome = FormFillOutcomeKind.BadRequest, Error = "maxTokens and maxCostUsd must be positive." };
        }

        var plan = await PlanAsync(request, token);

        if (plan.Error is not null)
        {
            return new FormFillStartResult { Outcome = plan.Outcome, Error = plan.Error };
        }

        var key = await _keys.CheckAsync(userId, plan.Profile!, plan.Model!, token);

        if (!key.CanRun)
        {
            return new FormFillStartResult { Outcome = FormFillOutcomeKind.BadRequest, Error = key.Error };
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
            Mode = AgentModes.FormFill,
            Status = AgentRunStatuses.Queued,
            EstimatedTokens = estimate.EstimatedInputTokens + estimate.EstimatedOutputTokens,
            EstimatedCostUsd = estimate.EstimatedCostUsd,
            MaxTokens = maxTokens,
            MaxCostUsd = maxCost,
            IncludeConfirmed = request.IncludeRejected,
        }, token);

        await _repository.SetTableFilterAsync(runId, plan.Filter, token);

        return new FormFillStartResult { Outcome = FormFillOutcomeKind.Ok, RunId = runId };
    }

    private async Task<Plan> PlanAsync(FormFillRunRangeRequest request, CancellationToken token)
    {
        if (request.Limit is < 1 or > MaxLimit)
        {
            return Plan.Fail(FormFillOutcomeKind.BadRequest, $"limit must be 1..{MaxLimit}.");
        }

        if (UnshackledWord.Application.Features.GrammarForms.Glosses.FormGlossSelection.TryCreate(request.Language, request.PartOfSpeech, out var selectionError) is not { } selection)
        {
            return Plan.Fail(FormFillOutcomeKind.BadRequest, selectionError!);
        }

        if (_profiles.Find(request.Profile) is not { } profile)
        {
            return Plan.Fail(FormFillOutcomeKind.BadRequest, $"Profile '{request.Profile}' is not configured (AgentMapping:Profiles).");
        }

        AgentPrompt prompt;

        try
        {
            prompt = _prompts.Get(AgentPromptProvider.FormFillLanguage);
        }
        catch (FileNotFoundException e)
        {
            return Plan.Fail(FormFillOutcomeKind.BadRequest, e.Message);
        }

        if (!FormFillTableFilter.TryParse(request.TableFilter, out var filter, out var filterError))
        {
            return Plan.Fail(FormFillOutcomeKind.BadRequest, filterError!);
        }

        var groups = await _repository.PlanAsync(selection, filter, EffectiveLimit(request.Limit), request.IncludeRejected, token: token);

        if (groups.Count == 0)
        {
            return Plan.Fail(FormFillOutcomeKind.NotFound, "No lemma group with empty slots is left in the selected tables (slots with a proposed, confirmed or rejected addition and slots an earlier run answered 'no such form' are skipped; set includeRejected to re-ask rejected and 'no such form' slots).");
        }

        return new Plan
        {
            Selection = selection,
            Profile = profile,
            Model = string.IsNullOrWhiteSpace(request.Model) ? profile.Model : request.Model.Trim(),
            Prompt = prompt,
            Groups = groups,
            Filter = filter,
        };
    }

    private sealed class Plan
    {
        public FormFillOutcomeKind Outcome { get; init; }
        public string? Error { get; init; }
        public UnshackledWord.Application.Features.GrammarForms.Glosses.FormGlossSelection? Selection { get; init; }
        public AgentProfile? Profile { get; init; }
        public string? Model { get; init; }
        public AgentPrompt? Prompt { get; init; }
        public IReadOnlyList<FormFillGroupPlan>? Groups { get; init; }
        public FormFillTableFilter? Filter { get; init; }

        public static Plan Fail(FormFillOutcomeKind outcome, string error) => new() { Outcome = outcome, Error = error };

        public FormFillRunEstimateResponse ToEstimate(long? maxTokens, decimal? maxCost)
        {
            var prefixTokens = FormFillPackage.EstimateTokens(Prompt!.StaticPrefix);
            long input = 0, cached = 0, output = 0;

            for (var i = 0; i < Groups!.Count; i++)
            {
                input += prefixTokens + FormFillPackage.EstimatePackageTokens(Groups[i]);
                cached += i == 0 ? 0 : prefixTokens;
                output += FormFillPackage.EstimateOutputTokens(Groups[i].Slots.Count);
            }

            input = (long)Math.Ceiling(input * AgentRunBudget.RetryMargin);
            cached = (long)Math.Ceiling(cached * AgentRunBudget.RetryMargin);
            output = (long)Math.Ceiling(output * AgentRunBudget.RetryMargin);

            var response = new FormFillRunEstimateResponse
            {
                Profile = Profile!.Name,
                Model = Model!,
                PromptVersion = Prompt.Version,
                Groups = Groups.Count,
                Slots = Groups.Sum(g => g.Slots.Count),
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
