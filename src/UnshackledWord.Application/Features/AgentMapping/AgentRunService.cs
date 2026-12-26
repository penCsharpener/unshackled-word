using Microsoft.Extensions.Configuration;
using UnshackledWord.Application.Features.AgentMapping.Lxx;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.RuntimeSettings;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Application.Features.AgentMapping;

public enum AgentRunPrepareOutcome
{
    Ok,
    BadRequest,
    NotFound,

    /// <summary>The run is active, or has a status that cannot be resumed.</summary>
    Conflict,
}

public sealed class AgentRunPrepareResult
{
    public AgentRunPrepareOutcome Outcome { get; init; }
    public string? Error { get; init; }
    public int RunId { get; init; }
}

public sealed class AgentRunEstimateResult
{
    public AgentRunPrepareOutcome Outcome { get; init; }
    public string? Error { get; init; }
    public AgentRunEstimateResponse? Estimate { get; init; }
}

public interface IAgentRunService
{
    IReadOnlyList<AgentProfile> Profiles { get; }

    /// <summary>Estimates a run; with <paramref name="userId"/> a missing or broken key of the caller is a warning, not an error.</summary>
    Task<AgentRunEstimateResult> EstimateAsync(AgentRunRangeRequest request, int? userId = null, CancellationToken token = default);

    /// <summary>Validates, creates the run (<c>queued</c>) and the AI user of the model; the caller starts <see cref="AgentRunExecutor"/> for the returned id.</summary>
    Task<AgentRunPrepareResult> CreateRunAsync(StartAgentRunRequest request, int userId, CancellationToken token = default);

    /// <summary>
    /// Checks that a run can continue with the key of <paramref name="userId"/> (the resumer's key pays for the rest), stores a raised cap,
    /// <c>KeyUserId</c>/<c>KeySource</c> and sets it <c>queued</c>; the caller starts the executor.
    /// </summary>
    Task<AgentRunPrepareResult> PrepareResumeAsync(ResumeAgentRunRequest request, int userId, bool activeInProcess, CancellationToken token = default);

    /// <summary>Sets a run <c>cancelled</c>; a running worker notices before its next package and stops after the package in flight.</summary>
    Task<AgentRunPrepareResult> CancelAsync(int runId, CancellationToken token = default);
}

/// <summary>Estimate, start, resume and cancel of agent runs (the work itself is <see cref="AgentRunExecutor"/>).</summary>
public sealed class AgentRunService : IAgentRunService
{
    private const int MaxVerses = 3000;

    private readonly IAgentPackageBuilder _builder;
    private readonly IAgentRunRepository _runs;
    private readonly IAgentStoreRepository _store;
    private readonly IAgentPromptProvider _prompts;
    private readonly AgentProfiles _profiles;
    private readonly IAgentRunCaps _caps;
    private readonly IAiKeyResolver _keys;

    public AgentRunService(IAgentPackageBuilder builder, IAgentRunRepository runs, IAgentStoreRepository store, IAgentPromptProvider prompts, IAiKeyResolver keys, IAgentRunCaps caps, IConfiguration configuration)
    {
        _keys = keys;
        _builder = builder;
        _runs = runs;
        _store = store;
        _prompts = prompts;
        _profiles = AgentProfiles.From(configuration);
        _caps = caps;
    }

    public IReadOnlyList<AgentProfile> Profiles => _profiles.Items;

    public async Task<AgentRunEstimateResult> EstimateAsync(AgentRunRangeRequest request, int? userId = null, CancellationToken token = default)
    {
        var plan = await PlanAsync(request, token);
        if (plan.Error is not null)
        {
            return new AgentRunEstimateResult { Outcome = plan.Outcome, Error = plan.Error };
        }

        var maxTokens = await _caps.MaxTokensAsync(plan.Profile!, plan.Model!, (request as StartAgentRunRequest)?.MaxTokens, token);
        var maxCost = (request as StartAgentRunRequest)?.MaxCostUsd ?? plan.Profile!.EffectiveMaxCost(plan.Model!);

        var estimate = plan.ToEstimate(maxTokens, maxCost);
        if (userId is { } caller && (await _keys.CheckAsync(caller, plan.Profile!, plan.Model!, token)).Error is { } keyProblem)
        {
            estimate.Warnings.Add(keyProblem);
        }

        return new AgentRunEstimateResult { Outcome = AgentRunPrepareOutcome.Ok, Estimate = estimate };
    }

    public async Task<AgentRunPrepareResult> CreateRunAsync(StartAgentRunRequest request, int userId, CancellationToken token = default)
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
            BibleBookId = request.Book,
            FromRefId = plan.FromRefId,
            ToRefId = plan.ToRefId,
            Mode = plan.Mode.ToDb(),
            IncludeConfirmed = plan.IncludeConfirmed,
            TextForm = plan.TextForm,
            BatchSize = LxxRunOptions.ToBatchSize(plan.SkipOpenProposals),
            Status = AgentRunStatuses.Queued,
            EstimatedTokens = estimate.EstimatedTotalTokens,
            EstimatedCostUsd = estimate.EstimatedCostUsd,
            MaxTokens = maxTokens,
            MaxCostUsd = maxCost,
        }, token);

        return new AgentRunPrepareResult { Outcome = AgentRunPrepareOutcome.Ok, RunId = runId };
    }

    public async Task<AgentRunPrepareResult> PrepareResumeAsync(ResumeAgentRunRequest request, int userId, bool activeInProcess, CancellationToken token = default)
    {
        var run = await _runs.GetRunAsync(request.RunId, token);
        if (run is null)
        {
            return new AgentRunPrepareResult { Outcome = AgentRunPrepareOutcome.NotFound, Error = $"Run {request.RunId} does not exist." };
        }

        if (activeInProcess || !AgentRunStatuses.CanResume(run.Status))
        {
            return new AgentRunPrepareResult { Outcome = AgentRunPrepareOutcome.Conflict, Error = $"Run {run.Id} is {(activeInProcess ? "still running" : run.Status)}; only failed, cancelled or budget-exceeded runs can be resumed." };
        }

        // roadmap 0041.8b: only one speaker-tag run is active at a time, also after a resume
        if (run.Mode == AgentModes.SpeakerTag
            && (await _runs.ListRunsAsync(200, token)).Any(r => r.Id != run.Id && r.Mode == AgentModes.SpeakerTag && AgentRunStatuses.IsActive(r.Status)))
        {
            return new AgentRunPrepareResult { Outcome = AgentRunPrepareOutcome.Conflict, Error = "A speaker-tag run is already active." };
        }

        if (request.MaxTokens is <= 0 || request.MaxCostUsd is <= 0)
        {
            return new AgentRunPrepareResult { Outcome = AgentRunPrepareOutcome.BadRequest, Error = "maxTokens and maxCostUsd must be positive." };
        }

        var spentTokens = run.InputTokens + run.OutputTokens;
        if (request.MaxTokens is { } newTokens && newTokens <= spentTokens)
        {
            return new AgentRunPrepareResult { Outcome = AgentRunPrepareOutcome.BadRequest, Error = $"maxTokens {newTokens} must exceed the {spentTokens} tokens already spent." };
        }

        if (request.MaxCostUsd is { } newCost && newCost <= run.CostUsd)
        {
            return new AgentRunPrepareResult { Outcome = AgentRunPrepareOutcome.BadRequest, Error = $"maxCostUsd {newCost} must exceed the {run.CostUsd} USD already spent." };
        }

        if (_profiles.Find(run.Profile) is not { } profile)
        {
            return new AgentRunPrepareResult { Outcome = AgentRunPrepareOutcome.BadRequest, Error = $"Profile '{run.Profile}' is not configured (AgentMapping:Profiles)." };
        }

        var key = await _keys.CheckAsync(userId, profile, run.Model, token);
        if (!key.CanRun)
        {
            return new AgentRunPrepareResult { Outcome = AgentRunPrepareOutcome.BadRequest, Error = key.Error };
        }

        if (request.MaxTokens is not null || request.MaxCostUsd is not null)
        {
            await _runs.SetCapsAsync(run.Id, request.MaxTokens ?? run.MaxTokens, request.MaxCostUsd ?? run.MaxCostUsd, token);
        }

        await _runs.SetRunKeyAsync(run.Id, key.KeyUserId, key.KeySource, token);
        var resumer = key.KeyUserId is { } keyUserId ? await _keys.DisplayNameAsync(keyUserId, token) : null;
        await _runs.SetRunStatusAsync(run.Id, AgentRunStatuses.Queued, ResumeNote(key.KeySource, resumer), token);

        return new AgentRunPrepareResult { Outcome = AgentRunPrepareOutcome.Ok, RunId = run.Id };
    }

    public async Task<AgentRunPrepareResult> CancelAsync(int runId, CancellationToken token = default)
    {
        var run = await _runs.GetRunAsync(runId, token);
        if (run is null)
        {
            return new AgentRunPrepareResult { Outcome = AgentRunPrepareOutcome.NotFound, Error = $"Run {runId} does not exist." };
        }

        if (!AgentRunStatuses.IsActive(run.Status))
        {
            return new AgentRunPrepareResult { Outcome = AgentRunPrepareOutcome.Conflict, Error = $"Run {runId} is already {run.Status}.", RunId = runId };
        }

        await _runs.SetRunStatusAsync(runId, AgentRunStatuses.Cancelled, "Cancelled by the maintainer; the package in flight finishes first.", token);

        return new AgentRunPrepareResult { Outcome = AgentRunPrepareOutcome.Ok, RunId = runId };
    }

    /// <summary>Roadmap 0032.6: resume runs on the resumer's key, so the note names them ("Resumed by {name} (own key).").</summary>
    public static string ResumeNote(string? keySource, string? resumer = null)
    {
        var by = string.IsNullOrWhiteSpace(resumer) ? string.Empty : $" by {resumer}";
        return keySource switch
        {
            AiKeySources.Own => $"Resumed{by} (own key).",
            AiKeySources.Operator => $"Resumed{by} (operator key).",
            _ => "Resumed.",
        };
    }

    private async Task<Plan> PlanAsync(AgentRunRangeRequest request, CancellationToken token)
    {
        if (request.Book is < 1 or > 66 || request.FromChapter < 1 || request.FromVerse < 1)
        {
            return Plan.Fail(AgentRunPrepareOutcome.BadRequest, "book must be 1..66 and fromChapter/fromVerse at least 1.");
        }

        var toChapter = request.ToChapter ?? request.FromChapter;
        var toVerse = request.ToVerse ?? (request.ToChapter is null ? request.FromVerse : 999);
        if (toChapter < request.FromChapter || (toChapter == request.FromChapter && toVerse < request.FromVerse))
        {
            return Plan.Fail(AgentRunPrepareOutcome.BadRequest, "The range ends before it starts.");
        }

        if (!AgentModes.TryParse(request.Mode, out var mode))
        {
            return Plan.Fail(AgentRunPrepareOutcome.BadRequest, AgentModes.ValidModesMessage);
        }

        if (mode == AgentMode.LxxTag && request.Book > 39)
        {
            return Plan.Fail(AgentRunPrepareOutcome.BadRequest, "mode lxx-tag needs an OT book (1..39); chapters and verses are Rahlfs numbers.");
        }

        var textForm = string.IsNullOrWhiteSpace(request.TextForm) ? null : request.TextForm.Trim().ToLowerInvariant();
        if (textForm is not (null or "og" or "th"))
        {
            return Plan.Fail(AgentRunPrepareOutcome.BadRequest, "textForm must be og or th.");
        }

        if (mode != AgentMode.LxxTag && (textForm is not null || request.IncludeConfirmed || request.SkipOpenProposals))
        {
            return Plan.Fail(AgentRunPrepareOutcome.BadRequest, "textForm, includeConfirmed and skipOpenProposals are only valid with mode lxx-tag.");
        }

        if (_profiles.Find(request.Profile) is not { } profile)
        {
            return Plan.Fail(AgentRunPrepareOutcome.BadRequest, $"Profile '{request.Profile}' is not configured (AgentMapping:Profiles).");
        }

        var model = string.IsNullOrWhiteSpace(request.Model) ? profile.Model : request.Model.Trim();
        var language = AgentPromptProvider.LanguageFor(request.Book, mode);
        AgentPrompt prompt;
        try
        {
            prompt = _prompts.Get(language);
        }
        catch (FileNotFoundException e)
        {
            return Plan.Fail(AgentRunPrepareOutcome.BadRequest, e.Message);
        }

        var range = new AgentRange { BibleBookId = request.Book, FromChapter = request.FromChapter, FromVerse = request.FromVerse, ToChapter = toChapter, ToVerse = toVerse };
        var built = await _builder.BuildAsync(new AgentBuildRequest
        {
            Range = range,
            Mode = mode,
            MaxVersesPerPackage = profile.EffectiveMaxVerses(model),
            DryRun = true,
            PromptVersion = prompt.Version,
            IncludeConfirmed = request.IncludeConfirmed,
            TextForm = textForm,
            SkipOpenProposals = request.SkipOpenProposals,
        }, token);

        if (built is null)
        {
            return Plan.Fail(AgentRunPrepareOutcome.NotFound, mode == AgentMode.LxxTag ? "The range has no LXX words." : "The range has no German words.");
        }

        if (built.Stats.Verses > MaxVerses)
        {
            return Plan.Fail(AgentRunPrepareOutcome.BadRequest, $"At most {MaxVerses} verses per run; split the range.");
        }

        return new Plan
        {
            Profile = profile,
            Model = model,
            Mode = mode,
            IncludeConfirmed = request.IncludeConfirmed,
            TextForm = textForm,
            SkipOpenProposals = request.SkipOpenProposals,
            Prompt = prompt,
            PrefixTokens = _builder.EstimateTokens(prompt.StaticPrefix),
            Built = built,
            FromRefId = AgentRange.RefId(request.Book, request.FromChapter, request.FromVerse),
            ToRefId = AgentRange.RefId(request.Book, toChapter, toVerse),
        };
    }

    private sealed class Plan
    {
        public AgentRunPrepareOutcome Outcome { get; init; }
        public string? Error { get; init; }
        public AgentProfile? Profile { get; init; }
        public string? Model { get; init; }
        public AgentMode Mode { get; init; }
        public bool IncludeConfirmed { get; init; }
        public string? TextForm { get; init; }
        public bool SkipOpenProposals { get; init; }
        public AgentPrompt? Prompt { get; init; }
        public int PrefixTokens { get; init; }
        public GetAgentPackageResponse? Built { get; init; }
        public int FromRefId { get; init; }
        public int ToRefId { get; init; }

        public static Plan Fail(AgentRunPrepareOutcome outcome, string error) => new() { Outcome = outcome, Error = error };

        public AgentRunEstimateResponse ToEstimate(long? maxTokens, decimal? maxCost)
        {
            var budget = AgentRunBudget.Estimate(Built!.Packages.Select(p => p.EstimatedTokens).ToList(), PrefixTokens, Profile!, Model!);
            var response = new AgentRunEstimateResponse
            {
                Profile = Profile!.Name,
                Model = Model!,
                PromptVersion = Prompt!.Version,
                Mode = Mode.ToDb(),
                Packages = Built.Packages.Count,
                Verses = Built.Packages.Sum(p => p.Package.Verses.Count),
                SkippedVerses = Built.Stats.SkippedVerses,
                PrefixTokens = PrefixTokens,
                EstimatedInputTokens = budget.InputTokens,
                EstimatedCachedInputTokens = budget.CachedInputTokens,
                EstimatedOutputTokens = budget.OutputTokens,
                EstimatedTotalTokens = budget.TotalTokens,
                EstimatedCostUsd = Math.Round(budget.CostUsd, 4),
                MaxTokens = maxTokens,
                MaxCostUsd = maxCost,
                Stats = Built.Stats,
            };

            response.ExceedsCap = (maxTokens is { } t && response.EstimatedTotalTokens > t) || (maxCost is { } c && response.EstimatedCostUsd > c);
            if (response.ExceedsCap)
            {
                response.Warnings.Add("The estimate is above a cap: the run stops with budget-exceeded before the package that would pass it; raise the cap and resume to continue.");
            }

            if (Profile.ModelSettings(Model!).InputPricePerMillion == 0 && Profile.ModelSettings(Model!).OutputPricePerMillion == 0)
            {
                response.Warnings.Add($"No prices configured for model '{Model}' (AgentMapping:Profiles:{Profile.Name}:Models); the cost shows as 0.");
            }

            return response;
        }
    }
}

/// <summary>Token and cost arithmetic of 07-providers-and-caching.md ("Budget"): the estimate before a run and the per-package figure of the hard cap.</summary>
public static class AgentRunBudget
{
    /// <summary>Output tokens per input token of a package (Mk 1: about 17k input and 5k output); refined from finished runs.</summary>
    public const double OutputPerInputFactor = 0.3;

    /// <summary>Margin on top of the estimate for resubmissions.</summary>
    public const double RetryMargin = 1.3;

    public static long PackageOutputTokens(long packageTokens) => (long)Math.Ceiling(packageTokens * OutputPerInputFactor);

    /// <summary>Tokens of one package call: the prefix, the package and the expected answer (no margin).</summary>
    public static long PackageTotalTokens(long packageTokens, long prefixTokens) => prefixTokens + packageTokens + PackageOutputTokens(packageTokens);

    public static decimal PackageCost(long packageTokens, long prefixTokens, bool prefixCached, AgentProfile profile, string model) =>
        profile.Cost(model, prefixTokens + packageTokens, prefixCached ? prefixTokens : 0, PackageOutputTokens(packageTokens));

    public static AgentRunBudgetEstimate Estimate(IReadOnlyList<int> packageTokens, long prefixTokens, AgentProfile profile, string model)
    {
        long input = 0, cached = 0, output = 0;
        for (var i = 0; i < packageTokens.Count; i++)
        {
            input += prefixTokens + packageTokens[i];
            cached += i == 0 ? 0 : prefixTokens;
            output += PackageOutputTokens(packageTokens[i]);
        }

        input = (long)Math.Ceiling(input * RetryMargin);
        cached = (long)Math.Ceiling(cached * RetryMargin);
        output = (long)Math.Ceiling(output * RetryMargin);

        return new AgentRunBudgetEstimate(input, cached, output, input + output, profile.Cost(model, input, cached, output));
    }
}

public sealed record AgentRunBudgetEstimate(long InputTokens, long CachedInputTokens, long OutputTokens, long TotalTokens, decimal CostUsd);
