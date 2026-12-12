using Microsoft.Extensions.Configuration;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.RuntimeSettings;
using UnshackledWord.Application.Features.StrongsGerman;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Dbo.StrongsGerman;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.StrongsGerman;

public enum StrongsGermanOutcome
{
    Ok,
    BadRequest,
    NotFound,

    /// <summary>The provider call failed (502).</summary>
    ProviderFailed,
}

public sealed class StrongsGermanTranslateResult
{
    public StrongsGermanOutcome Outcome { get; init; }
    public string? Error { get; init; }
    public StrongsGermanTranslateResponse? Response { get; init; }
}

public sealed class StrongsGermanEstimateResult
{
    public StrongsGermanOutcome Outcome { get; init; }
    public string? Error { get; init; }
    public StrongsGermanRunEstimateResponse? Estimate { get; init; }
}

public sealed class StrongsGermanStartResult
{
    public StrongsGermanOutcome Outcome { get; init; }
    public string? Error { get; init; }
    public int RunId { get; init; }
}

/// <summary>
/// Translation of Strong's texts into German (roadmap 0036.2): <see cref="TranslateAsync"/> translates one entry on demand (the button of the Strong's page), the
/// estimate and start of a bulk run select entries without German text by frequency (<see cref="StrongsGermanRunExecutor"/> does the work). Both are
/// <c>AgentRuns</c> rows of mode <c>strongs-german</c>, so key, caps, cost and status are the ones of every run. Single calls get the profile's caps, bulk runs the request's.
/// </summary>
public sealed class StrongsGermanTranslateService
{
    public const int DefaultLimit = 100;
    public const int MaxLimit = 500;

    private readonly IStrongsLexiconRepository _lexicon;
    private readonly IStrongsGermanTextRepository _texts;
    private readonly StrongsGermanRunRepository _runRepository;
    private readonly StrongsGermanTranslator _translator;
    private readonly IAgentRunRepository _runs;
    private readonly IAgentStoreRepository _store;
    private readonly IAgentPromptProvider _prompts;
    private readonly IAiKeyResolver _keys;
    private readonly IAgentModelClientFactory _clients;
    private readonly AgentProfiles _profiles;
    private readonly IAgentRunCaps _caps;

    public StrongsGermanTranslateService(IStrongsLexiconRepository lexicon, IStrongsGermanTextRepository texts, StrongsGermanRunRepository runRepository,
        StrongsGermanTranslator translator, IAgentRunRepository runs, IAgentStoreRepository store, IAgentPromptProvider prompts,
        IAiKeyResolver keys, IAgentModelClientFactory clients, IAgentRunCaps caps, IConfiguration configuration)
    {
        _lexicon = lexicon;
        _texts = texts;
        _runRepository = runRepository;
        _translator = translator;
        _runs = runs;
        _store = store;
        _prompts = prompts;
        _keys = keys;
        _clients = clients;
        _profiles = AgentProfiles.From(configuration);
        _caps = caps;
    }

    public static int EffectiveLimit(int? limit) => limit ?? DefaultLimit;

    // ---- one entry on demand -----------------------------------------------------------------------------------------------------

    public async Task<StrongsGermanTranslateResult> TranslateAsync(StrongsGermanTranslateRequest request, int userId, CancellationToken token = default)
    {
        if (!StrongsNumber.TryNormalize(request.Strongs, out var normalized, out var hebrew))
        {
            return Fail(StrongsGermanOutcome.BadRequest, "strongs must be a Strong's number such as H1254 or G0094.");
        }

        if (request.Kinds is { } kinds && (kinds.Count == 0 || kinds.Any(k => !StrongsGermanSources.IsTranslatable(k))))
        {
            return Fail(StrongsGermanOutcome.BadRequest, "kinds may hold lexicon, derivation and strongsDef (kjvDef is never translated).");
        }

        if (_profiles.Find(request.Profile) is not { } profile)
        {
            return Fail(StrongsGermanOutcome.BadRequest, $"Profile '{request.Profile}' is not configured (AgentMapping:Profiles).");
        }

        var parsed = StrongsNumber.Parse(normalized).Value!.Value;
        var entries = await _lexicon.GetEntriesAsync(parsed, token);
        var entry = entries.FirstOrDefault(e => e.Number == parsed.Number && (e.Extra ?? string.Empty) == (parsed.Extra ?? string.Empty)) ?? (entries.Count == 1 ? entries[0] : null);
        var lexiconKey = entry is null ? null : StrongsGermanText.LexiconKey(entry.LanguageId, entry.Number, entry.Extra);
        var dictionary = await _texts.GetDictionaryEntryAsync(StrongsGermanText.DictionaryKey(hebrew, parsed.Number), token);
        var (sources, skipped) = StrongsGermanSources.Build(lexiconKey, entry?.Lexicon, dictionary, request.Kinds?.Distinct().ToList());

        if (sources.Count == 0 && skipped.Count == 0)
        {
            return Fail(StrongsGermanOutcome.NotFound, $"No English text to translate for {normalized}.");
        }

        var response = new StrongsGermanTranslateResponse { Strongs = normalized, Profile = profile.Name };
        response.Items.AddRange(skipped.Select(s => new StrongsGermanTranslateItem { Key = s.Key, Kind = s.Kind, Outcome = "skipped", Reason = s.Reason }));

        if (sources.Count == 0)
        {
            return new StrongsGermanTranslateResult { Outcome = StrongsGermanOutcome.Ok, Response = response };
        }

        var model = string.IsNullOrWhiteSpace(request.Model) ? profile.Model : request.Model.Trim();
        AgentPrompt prompt;

        try
        {
            prompt = _prompts.Get(AgentPromptProvider.StrongsGermanLanguage);
        }
        catch (FileNotFoundException e)
        {
            return Fail(StrongsGermanOutcome.BadRequest, e.Message);
        }

        var key = await _keys.CheckAsync(userId, profile, model, token);

        if (!key.CanRun)
        {
            return Fail(StrongsGermanOutcome.BadRequest, key.Error ?? "No usable key for the profile.");
        }

        var runId = await _store.CreateRunAsync(new AgentRunInsert
        {
            CreatedByUserId = userId,
            AiUserId = await _runs.GetOrCreateAiUserAsync(model, token),
            KeyUserId = key.KeyUserId,
            KeySource = key.KeySource,
            Profile = profile.Name,
            Model = model,
            PromptVersion = prompt.Version,
            BibleBookId = 0,
            FromRefId = 1,
            ToRefId = 1,
            Mode = AgentModes.StrongsGerman,
            Status = AgentRunStatuses.Running,
            StatusNote = $"Single entry {normalized}.",
            MaxTokens = await _caps.MaxTokensAsync(profile, model, null, token),
            MaxCostUsd = profile.EffectiveMaxCost(model),
        }, token);

        var run = (await _runs.GetRunAsync(runId, CancellationToken.None))!;
        var (agentKey, keyError) = await AgentRunKey.ResolveAsync(_keys, _clients, profile, run, token: CancellationToken.None);

        if (agentKey is null)
        {
            await _runs.SetRunStatusUnlessCancelledAsync(runId, AgentRunStatuses.Failed, keyError, CancellationToken.None);

            return Fail(StrongsGermanOutcome.BadRequest, keyError ?? "No usable key for the profile.");
        }

        StrongsGermanCallResult call;

        try
        {
            call = await _translator.TranslateAsync(agentKey.Client, profile, prompt, run, normalized, sources, token);
            await agentKey.SucceededAsync(CancellationToken.None);
        }
        catch (AgentModelException e)
        {
            await _runs.AddRunUsageAsync(runId, e.InputTokens, e.CachedInputTokens, e.OutputTokens, profile.Cost(model, e.InputTokens, e.CachedInputTokens, e.OutputTokens), CancellationToken.None);
            var note = e.Kind is AgentModelErrorKind.Auth ? await agentKey.RejectedAsync(e, CancellationToken.None) : $"{e.Kind}: {e.Message}";
            await _runs.SetRunStatusUnlessCancelledAsync(runId, AgentRunStatuses.Failed, note, CancellationToken.None);

            return Fail(StrongsGermanOutcome.ProviderFailed, note);
        }

        await _runs.SetRunStatusUnlessCancelledAsync(runId, AgentRunStatuses.Completed,
            $"Single entry {normalized}: {call.Items.Count(i => i.Proposed)} proposed, {call.Items.Count(i => !i.Proposed)} rejected.", CancellationToken.None);

        var finished = (await _runs.GetRunAsync(runId, CancellationToken.None))!;
        response.RunId = runId;
        response.Model = model;
        response.PromptVersion = prompt.Version;
        response.InputTokens = finished.InputTokens;
        response.OutputTokens = finished.OutputTokens;
        response.CostUsd = finished.CostUsd;

        var rows = await _texts.GetByKeysAsync(sources.Select(s => s.Key).Distinct().ToList(), token);

        foreach (var item in call.Items)
        {
            var source = sources.First(s => s.Key == item.Key && s.Kind == item.Kind);
            response.Items.Add(new StrongsGermanTranslateItem
            {
                Key = item.Key,
                Kind = item.Kind,
                Outcome = item.Proposed ? "proposed" : "rejected",
                Reason = item.Reason,
                State = StrongsGermanReviewService.BuildState(item.Key, item.Kind, rows, source.Raw),
            });
        }

        return new StrongsGermanTranslateResult { Outcome = StrongsGermanOutcome.Ok, Response = response };
    }

    private static StrongsGermanTranslateResult Fail(StrongsGermanOutcome outcome, string error) => new() { Outcome = outcome, Error = error };

    // ---- bulk run ----------------------------------------------------------------------------------------------------------------

    public async Task<StrongsGermanEstimateResult> EstimateAsync(StrongsGermanRunRangeRequest request, int? userId = null, CancellationToken token = default)
    {
        var plan = await PlanAsync(request, token);

        if (plan.Error is not null)
        {
            return new StrongsGermanEstimateResult { Outcome = plan.Outcome, Error = plan.Error };
        }

        var estimate = plan.ToEstimate(null, null);

        if (userId is { } caller && (await _keys.CheckAsync(caller, plan.Profile!, plan.Model!, token)).Error is { } keyProblem)
        {
            estimate.Warnings.Add(keyProblem);
        }

        return new StrongsGermanEstimateResult { Outcome = StrongsGermanOutcome.Ok, Estimate = estimate };
    }

    public async Task<StrongsGermanStartResult> CreateRunAsync(StartStrongsGermanRunRequest request, int userId, CancellationToken token = default)
    {
        var plan = await PlanAsync(request, token);

        if (plan.Error is not null)
        {
            return new StrongsGermanStartResult { Outcome = plan.Outcome, Error = plan.Error };
        }

        var key = await _keys.CheckAsync(userId, plan.Profile!, plan.Model!, token);

        if (!key.CanRun)
        {
            return new StrongsGermanStartResult { Outcome = StrongsGermanOutcome.BadRequest, Error = key.Error };
        }

        if (request.MaxTokens is <= 0 || request.MaxCostUsd is <= 0)
        {
            return new StrongsGermanStartResult { Outcome = StrongsGermanOutcome.BadRequest, Error = "maxTokens and maxCostUsd must be positive." };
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
            Profile = plan.Profile.Name,
            Model = plan.Model!,
            PromptVersion = plan.Prompt!.Version,
            BibleBookId = 0,
            FromRefId = 1,
            ToRefId = EffectiveLimit(request.Limit),
            Mode = AgentModes.StrongsGerman,
            Status = AgentRunStatuses.Queued,
            EstimatedTokens = estimate.EstimatedInputTokens + estimate.EstimatedOutputTokens,
            EstimatedCostUsd = estimate.EstimatedCostUsd,
            MaxTokens = maxTokens,
            MaxCostUsd = maxCost,
            IncludeConfirmed = request.IncludeRejected,
        }, token);

        return new StrongsGermanStartResult { Outcome = StrongsGermanOutcome.Ok, RunId = runId };
    }

    private async Task<Plan> PlanAsync(StrongsGermanRunRangeRequest request, CancellationToken token)
    {
        if (request.Limit is < 1 or > MaxLimit)
        {
            return Plan.Fail(StrongsGermanOutcome.BadRequest, $"limit must be 1..{MaxLimit}.");
        }

        if (_profiles.Find(request.Profile) is not { } profile)
        {
            return Plan.Fail(StrongsGermanOutcome.BadRequest, $"Profile '{request.Profile}' is not configured (AgentMapping:Profiles).");
        }

        AgentPrompt prompt;

        try
        {
            prompt = _prompts.Get(AgentPromptProvider.StrongsGermanLanguage);
        }
        catch (FileNotFoundException e)
        {
            return Plan.Fail(StrongsGermanOutcome.BadRequest, e.Message);
        }

        var plans = await _runRepository.PlanAsync(EffectiveLimit(request.Limit), request.IncludeRejected, token);

        if (plans.Count == 0)
        {
            return Plan.Fail(StrongsGermanOutcome.NotFound, "No entry without German text is left (or every one was rejected by a former run; set includeRejected).");
        }

        return new Plan { Profile = profile, Model = string.IsNullOrWhiteSpace(request.Model) ? profile.Model : request.Model.Trim(), Prompt = prompt, Plans = plans };
    }

    private sealed class Plan
    {
        public StrongsGermanOutcome Outcome { get; init; }
        public string? Error { get; init; }
        public AgentProfile? Profile { get; init; }
        public string? Model { get; init; }
        public AgentPrompt? Prompt { get; init; }
        public IReadOnlyList<StrongsGermanEntryPlan>? Plans { get; init; }

        public static Plan Fail(StrongsGermanOutcome outcome, string error) => new() { Outcome = outcome, Error = error };

        public StrongsGermanRunEstimateResponse ToEstimate(long? maxTokens, decimal? maxCost)
        {
            var prefixTokens = StrongsGermanPackage.EstimateTokens(Prompt!.StaticPrefix);
            long input = 0, cached = 0, output = 0;

            for (var i = 0; i < Plans!.Count; i++)
            {
                input += prefixTokens + StrongsGermanRunExecutor.EstimatePackageTokens(Plans[i]);
                cached += i == 0 ? 0 : prefixTokens;
                output += StrongsGermanPackage.EstimateOutputTokens(Plans[i].Sources);
            }

            input = (long)Math.Ceiling(input * AgentRunBudget.RetryMargin);
            cached = (long)Math.Ceiling(cached * AgentRunBudget.RetryMargin);
            output = (long)Math.Ceiling(output * AgentRunBudget.RetryMargin);

            var response = new StrongsGermanRunEstimateResponse
            {
                Profile = Profile!.Name,
                Model = Model!,
                PromptVersion = Prompt.Version,
                Entries = Plans.Count,
                Texts = Plans.Sum(p => p.Sources.Count),
                EstimatedInputTokens = input,
                EstimatedOutputTokens = output,
                EstimatedCostUsd = Math.Round(Profile.Cost(Model!, input, cached, output), 4),
            };

            if ((maxTokens is { } t && input + output > t) || (maxCost is { } c && response.EstimatedCostUsd > c))
            {
                response.Warnings.Add("The estimate is above a cap: the run stops with budget-exceeded before the entry that would pass it; raise the cap and resume to continue.");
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
