using Microsoft.Extensions.Configuration;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.RuntimeSettings;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Features.Speakers.AiRun;
using UnshackledWord.Domain.WebApi.Speakers;

namespace UnshackledWord.Infrastructure.Speakers.AiRun;

public enum SpeakerRunOutcomeKind
{
    Ok,
    BadRequest,
    NotFound,
    Conflict,
}

public sealed record SpeakerRunEstimateResult(SpeakerRunOutcomeKind Outcome, string? Error = null, SpeakerRunEstimateResponse? Estimate = null);

public sealed record SpeakerRunStartResult(SpeakerRunOutcomeKind Outcome, string? Error = null, int RunId = 0);

/// <summary>
/// Estimate, start and report of <c>speaker-tag</c> runs (roadmap 0041.8b); <see cref="SpeakerRunExecutor"/> does the work. The estimate builds the real
/// packages. An <c>AgentRuns</c> row of mode <c>speaker-tag</c>, so key, caps, cost, status, cancel and resume are the ones of every run.
/// </summary>
public sealed class SpeakerRunService
{
    public const string AlreadyActive = "A speaker-tag run is already active.";

    private const int MaxReportItems = 500;

    // one API process starts runs: the check for an active run and the insert belong together
    private static readonly SemaphoreSlim Starting = new(1, 1);

    private readonly SpeakerRunRepository _repository;
    private readonly ISpeakerRunDataRepository _data;
    private readonly SpeakerPackageLoader _loader;
    private readonly IAgentRunRepository _runs;
    private readonly IAgentStoreRepository _store;
    private readonly IAgentPromptProvider _prompts;
    private readonly IAiKeyResolver _keys;
    private readonly IAgentRunCaps _caps;
    private readonly AgentProfiles _profiles;

    public SpeakerRunService(SpeakerRunRepository repository, ISpeakerRunDataRepository data, SpeakerPackageLoader loader, IAgentRunRepository runs,
        IAgentStoreRepository store, IAgentPromptProvider prompts, IAiKeyResolver keys, IAgentRunCaps caps, IConfiguration configuration)
    {
        _repository = repository;
        _data = data;
        _loader = loader;
        _runs = runs;
        _store = store;
        _prompts = prompts;
        _keys = keys;
        _caps = caps;
        _profiles = AgentProfiles.From(configuration);
    }

    public async Task<SpeakerRunEstimateResult> EstimateAsync(SpeakerRunRangeRequest request, int? userId = null, CancellationToken token = default)
    {
        var (plan, error) = await PlanAsync(request, token);

        if (plan is null)
        {
            return new SpeakerRunEstimateResult(error!.Outcome, error.Error);
        }

        var maxTokens = await _caps.MaxTokensAsync(plan.Profile, plan.Model, null, token);
        var estimate = await ToEstimateAsync(plan, maxTokens, plan.Profile.EffectiveMaxCost(plan.Model), token);

        if (userId is { } caller && (await _keys.CheckAsync(caller, plan.Profile, plan.Model, token)).Error is { } keyProblem)
        {
            estimate.Warnings.Add(keyProblem);
        }

        return new SpeakerRunEstimateResult(SpeakerRunOutcomeKind.Ok, Estimate: estimate);
    }

    public async Task<SpeakerRunStartResult> CreateRunAsync(StartSpeakerRunRequest request, int userId, CancellationToken token = default)
    {
        if (request.MaxTokens is <= 0 || request.MaxCostUsd is <= 0)
        {
            return new SpeakerRunStartResult(SpeakerRunOutcomeKind.BadRequest, "maxTokens and maxCostUsd must be positive.");
        }

        if (await _repository.HasActiveRunAsync(token))
        {
            return new SpeakerRunStartResult(SpeakerRunOutcomeKind.Conflict, AlreadyActive);
        }

        var (plan, error) = await PlanAsync(request, token);

        if (plan is null)
        {
            return new SpeakerRunStartResult(error!.Outcome, error.Error);
        }

        var key = await _keys.CheckAsync(userId, plan.Profile, plan.Model, token);

        if (!key.CanRun)
        {
            return new SpeakerRunStartResult(SpeakerRunOutcomeKind.BadRequest, key.Error);
        }

        var maxTokens = await _caps.MaxTokensAsync(plan.Profile, plan.Model, request.MaxTokens, token);
        var maxCost = request.MaxCostUsd ?? plan.Profile.EffectiveMaxCost(plan.Model);
        var estimate = await ToEstimateAsync(plan, maxTokens, maxCost, token);

        if (estimate.CalibrationNeeded && !request.WithoutCalibration)
        {
            return new SpeakerRunStartResult(SpeakerRunOutcomeKind.BadRequest,
                "calibrationNeeded: the model has no passed calibration for this prompt version; run a calibration or set withoutCalibration.");
        }

        var (from, to) = Range(plan);

        await Starting.WaitAsync(token);

        try
        {
            if (await _repository.HasActiveRunAsync(token))
            {
                return new SpeakerRunStartResult(SpeakerRunOutcomeKind.Conflict, AlreadyActive);
            }

            var runId = await _store.CreateRunAsync(new AgentRunInsert
            {
                CreatedByUserId = userId,
                AiUserId = await _runs.GetOrCreateAiUserAsync(plan.Model, token),
                KeyUserId = key.KeyUserId,
                KeySource = key.KeySource,
                Profile = plan.Profile.Name,
                Model = plan.Model,
                PromptVersion = plan.Prompt.Version,
                BibleBookId = plan.BibleBookId ?? 0,
                FromRefId = from,
                ToRefId = to,
                Mode = AgentModes.SpeakerTag,
                Status = AgentRunStatuses.Queued,
                EstimatedTokens = estimate.EstimatedInputTokens + estimate.EstimatedOutputTokens,
                EstimatedCostUsd = estimate.EstimatedCostUsd,
                MaxTokens = maxTokens,
                MaxCostUsd = maxCost,
                IncludeConfirmed = plan.AskAgain,
            }, token);

            try
            {
                // not the token of the request: a run without its passages would stay queued and block every later start
                await _repository.CreatePlanAsync(runId, plan.Selection, plan.BibleBookId, plan.Tasks.Select(t => t.Passage).ToList(), CancellationToken.None);
            }
            catch
            {
                await _runs.SetRunStatusAsync(runId, AgentRunStatuses.Failed, "The run could not be prepared.", CancellationToken.None);
                throw;
            }

            return new SpeakerRunStartResult(SpeakerRunOutcomeKind.Ok, RunId: runId);
        }
        finally
        {
            Starting.Release();
        }
    }

    /// <summary>Null for an unknown run or a run of another mode.</summary>
    public async Task<SpeakerRunReportResponse?> GetReportAsync(int runId, CancellationToken token = default)
    {
        var run = await _runs.GetRunAsync(runId, token);

        if (run is null || run.Mode != AgentModes.SpeakerTag || await _repository.GetRunAsync(runId, token) is not { } stored)
        {
            return null;
        }

        var passages = await _repository.GetPassagesAsync(runId, token);
        var results = passages.Select(SpeakerRunRepository.ReadResult).OfType<SpeakerPassageResult>().ToList();
        var states = await _repository.GetStateCountsAsync(runId, token);
        var speakers = (await _data.GetSpeakersAsync(token)).ToDictionary(s => s.Id);
        var items = (await _repository.GetOpenItemsAsync(runId, MaxReportItems, token))
            .Select(i => new SpeakerRunReportItem
            {
                Kind = i.Kind, Id = i.Id, BibleBookId = i.BibleBookId, Chapter = i.Chapter, Verse = i.FirstVerse, Name = i.Name,
                SuggestedSpeakerId = SpeakerSuggestion.ByName(i.Name, speakers.Values), Confidence = i.Confidence, Reason = i.Reason,
            })
            .Concat(passages.Where(p => p.State == "failed").Select(p => new SpeakerRunReportItem
            {
                Kind = "failed", BibleBookId = p.BibleBookId, Chapter = p.Chapter, Verse = p.FromVerse, ToVerse = p.ToVerse, Reason = p.Problem,
            }))
            .OrderBy(i => i.BibleBookId).ThenBy(i => i.Chapter).ThenBy(i => i.Verse)
            .Take(MaxReportItems)
            .ToList();

        var calibration = stored.Selection == SpeakerRunSelections.Calibration ? Calibration(run, passages, true) : null;
        var named = items.Select(i => i.SuggestedSpeakerId)
            .Concat(calibration?.Differences?.SelectMany(d => new[] { d.Expected, d.Answered }) ?? [])
            .OfType<int>()
            .ToHashSet();

        return new SpeakerRunReportResponse
        {
            RunId = runId,
            Selection = stored.Selection,
            BibleBookId = stored.BibleBookId,
            Passages = passages.Count,
            Answered = passages.Count(p => p.State == "answered"),
            Failed = passages.Count(p => p.State == "failed"),
            Words = results.Sum(r => r.Words),
            Proposed = results.Sum(r => r.Proposed),
            Unknown = results.Sum(r => r.Unknown),
            Invalid = results.Sum(r => r.Invalid),
            Same = results.Sum(r => r.Same),
            Overtaken = results.Sum(r => r.Overtaken),
            Review = new SpeakerRunReviewCounts
            {
                Pending = states.GetValueOrDefault("pending"),
                Accepted = states.GetValueOrDefault("accepted"),
                Changed = states.GetValueOrDefault("changed"),
                Rejected = states.GetValueOrDefault("rejected"),
                Superseded = states.GetValueOrDefault("superseded"),
            },
            Calibration = calibration,
            Items = items,
            Speakers = named.Where(speakers.ContainsKey).Order().Select(id => speakers[id])
                .Select(s => new SpeakerResponse { Id = s.Id, Key = s.Key, NameDe = s.NameDe, NameEn = s.NameEn, ColorRank = s.ColorRank })
                .ToList(),
        };
    }

    private static SpeakerCalibrationResponse Calibration(AgentRunRecord run, IReadOnlyList<SpeakerStoredPassage> passages, bool differences)
    {
        var scores = passages.Select(SpeakerRunRepository.ReadResult).Select(r => r?.Calibration).OfType<SpeakerScore>().ToList();
        var score = SpeakerCalibrationScore.Add(scores);

        return new SpeakerCalibrationResponse
        {
            RunId = run.Id,
            Model = run.Model,
            PromptVersion = run.PromptVersion,
            FinishedAt = run.FinishedAt is { } finished ? new DateTimeOffset(DateTime.SpecifyKind(finished, DateTimeKind.Utc)) : null,
            Verses = scores.Count,
            Words = score.Words,
            Matching = score.Matching,
            Wrong = score.Wrong,
            Unknown = score.Unknown,
            Border = score.Border,
            Speeches = score.Speeches,
            SpeechesRight = score.SpeechesRight,
            Agreement = SpeakerCalibrationScore.Agreement(score),
            UnknownShare = SpeakerCalibrationScore.UnknownShare(score),
            Passed = SpeakerCalibrationScore.Passed(score),
            Differences = differences
                ? score.Differences.Select(d => new SpeakerCalibrationDifference
                    {
                        Kind = d.Kind, BibleBookId = d.BibleBookId, Chapter = d.Chapter, Verse = d.Verse, From = d.From, To = d.To, Words = d.Words,
                        Expected = d.Expected, Answer = d.Answer, Answered = d.Answered, Confidence = d.Confidence, Reason = d.Reason,
                    })
                    .ToList()
                : null,
        };
    }

    private sealed record Plan(string Selection, int? BibleBookId, bool AskAgain, AgentProfile Profile, string Model, AgentPrompt Prompt,
        IReadOnlyList<SpeakerPackageTask> Tasks);

    private sealed record PlanError(SpeakerRunOutcomeKind Outcome, string Error);

    private static (Plan? Plan, PlanError? Error) Fail(string error, SpeakerRunOutcomeKind outcome = SpeakerRunOutcomeKind.BadRequest) =>
        (null, new PlanError(outcome, error));

    private async Task<(Plan? Plan, PlanError? Error)> PlanAsync(SpeakerRunRangeRequest request, CancellationToken token)
    {
        var selection = request.Selection;

        if (!SpeakerRunSelections.IsValid(selection))
        {
            return Fail("selection must be gaps, uncertain, range or calibration.");
        }

        if (request.Limit is < 1 or > SpeakerRunSelections.MaxLimit)
        {
            return Fail($"limit must be 1..{SpeakerRunSelections.MaxLimit}.");
        }

        if (request.BibleBookId is < 1 or > 66)
        {
            return Fail("bibleBookId must be 1..66.");
        }

        if (_profiles.Find(request.Profile) is not { } profile)
        {
            return Fail($"Profile '{request.Profile}' is not configured (AgentMapping:Profiles).");
        }

        AgentPrompt prompt;

        try
        {
            prompt = _prompts.Get(AgentPromptProvider.SpeakerTagLanguage);
        }
        catch (FileNotFoundException e)
        {
            return Fail(e.Message);
        }

        var calibration = selection == SpeakerRunSelections.Calibration;
        var book = calibration ? null : request.BibleBookId;
        var askAgain = !calibration && request.AskAgain;
        var limit = calibration ? null : request.Limit;
        List<SpeakerPackageRequest> requests;

        if (calibration)
        {
            var data = await _repository.GetCalibrationDataAsync(token);
            requests = SpeakerCalibrationSet.Select(data)
                .Select(v => new SpeakerPackageRequest(v.Passage, verses => SpeakerCalibrationSet.Withheld(verses, v.Passage), v.NamedSpeakerIds))
                .ToList();
        }
        else if (selection == SpeakerRunSelections.Range)
        {
            if (book is not { } id || request.FromChapter is not { } fromChapter || request.FromVerse is not { } fromVerse
                || request.ToChapter is not { } toChapter || request.ToVerse is not { } toVerse
                || fromChapter is < 1 or > 999 || toChapter is < 1 or > 999 || fromVerse is < 0 or > 999 || toVerse is < 0 or > 999)
            {
                return Fail("range needs bibleBookId, fromChapter, fromVerse, toChapter and toVerse.");
            }

            var verses = await _data.GetVersesAsync(id * 1_000_000 + fromChapter * 1000 + fromVerse, id * 1_000_000 + toChapter * 1000 + toVerse, token);

            if (verses.Count > SpeakerRunSelections.MaxRangeVerses)
            {
                return Fail($"range has {verses.Count} verses, at most {SpeakerRunSelections.MaxRangeVerses}.");
            }

            requests = SpeakerRunPassages.Group(verses).Select(p => new SpeakerPackageRequest(p)).ToList();
        }
        else
        {
            var words = await _data.GetAskedWordsAsync(selection, book, askAgain, token);
            requests = SpeakerRunPassages.Group(words.Select(w => w.HebRefId), limit).Select(p => new SpeakerPackageRequest(p)).ToList();
        }

        IEnumerable<SpeakerPackageTask> tasks = (await _loader.LoadAsync(requests, selection, askAgain, token)).OfType<SpeakerPackageTask>();

        if (limit is { } most)
        {
            tasks = tasks.Take(most);
        }

        var list = tasks.ToList();

        return list.Count == 0
            ? Fail("Nothing is left to ask in this selection.", SpeakerRunOutcomeKind.NotFound)
            : (new Plan(selection, book, askAgain, profile, string.IsNullOrWhiteSpace(request.Model) ? profile.Model : request.Model.Trim(), prompt, list), null);
    }

    private static (int From, int To) Range(Plan plan) =>
        plan.Selection == SpeakerRunSelections.Range
            ? (plan.Tasks[0].Passage.FromHebRefId, plan.Tasks[^1].Passage.ToHebRefId)
            : plan.BibleBookId is { } book
                ? (book * 1_000_000 + 1001, book * 1_000_000 + 999_999)
                : (1_001_001, 66_999_999);

    private async Task<SpeakerRunEstimateResponse> ToEstimateAsync(Plan plan, long? maxTokens, decimal? maxCost, CancellationToken token)
    {
        var batches = SpeakerPackage.Batches(plan.Tasks);
        var prefix = SpeakerPackage.EstimateTokens(plan.Prompt.StaticPrefix);
        long input = 0, cached = 0, output = 0;

        for (var i = 0; i < batches.Count; i++)
        {
            var message = SpeakerPackage.UserMessage(SpeakerPackage.Json(batches[i].Select((t, n) => new SpeakerRequestTask($"{n + 1}", t))));
            input += prefix + SpeakerPackage.EstimateTokens(message);
            cached += i == 0 ? 0 : prefix;
            output += SpeakerPackage.EstimateOutputTokens(batches[i]);
        }

        input = (long)Math.Ceiling(input * AgentRunBudget.RetryMargin);
        cached = (long)Math.Ceiling(cached * AgentRunBudget.RetryMargin);
        output = (long)Math.Ceiling(output * AgentRunBudget.RetryMargin);

        var settings = plan.Profile.ModelSettings(plan.Model);
        var priced = settings.InputPricePerMillion != 0 || settings.OutputPricePerMillion != 0;
        var cost = Math.Round(plan.Profile.Cost(plan.Model, input, cached, output), 4);
        var row = await _repository.GetLatestCalibrationAsync(plan.Model, plan.Prompt.Version, token);
        SpeakerCalibrationResponse? calibration = null;

        if (row is not null && await _runs.GetRunAsync(row.RunId, token) is { } run)
        {
            calibration = Calibration(run, await _repository.GetPassagesAsync(run.Id, token), false);
        }

        var response = new SpeakerRunEstimateResponse
        {
            Profile = plan.Profile.Name,
            Model = plan.Model,
            PromptVersion = plan.Prompt.Version,
            Passages = plan.Tasks.Count,
            Verses = plan.Tasks.SelectMany(t => t.AskedWords).Select(w => w.HebRefId).Distinct().Count(),
            Words = plan.Tasks.Sum(t => t.AskedWords.Count()),
            Requests = batches.Count,
            EstimatedInputTokens = input,
            EstimatedCachedInputTokens = cached,
            EstimatedOutputTokens = output,
            EstimatedCostUsd = priced ? cost : null,
            MaxTokens = maxTokens,
            MaxCostUsd = maxCost,
            ExceedsCap = (maxTokens is { } t && input + output > t) || (maxCost is { } c && cost > c),
            Calibration = calibration,
            CalibrationNeeded = plan.Selection is SpeakerRunSelections.Gaps or SpeakerRunSelections.Uncertain && calibration is not { Passed: true },
        };

        if (response.ExceedsCap)
        {
            response.Warnings.Add("The estimate is above a cap: the run stops with budget-exceeded before the request that would pass it; raise the cap and resume to continue.");
        }

        if (!priced)
        {
            response.Warnings.Add($"No prices configured for model '{plan.Model}' (AgentMapping:Profiles:{plan.Profile.Name}:Models); the cost is unknown.");
        }

        return response;
    }
}
