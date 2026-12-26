using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Features.Speakers.AiRun;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;

namespace UnshackledWord.Infrastructure.Speakers.AiRun;

/// <summary>
/// The run loop of mode <c>speaker-tag</c> (roadmap 0041.8b): the passages stored at the start that are not answered, batch by batch, each built from
/// fresh data. A passage is <c>answered</c> in the transaction that stores its proposals; a calibration stores only the score. Cancel, caps and key are
/// checked before every request.
/// </summary>
public sealed class SpeakerRunExecutor
{
    public const int MaxConsecutiveFailures = 3;

    private readonly SpeakerRunRepository _repository;
    private readonly SpeakerTagger _tagger;
    private readonly SpeakerPackageLoader _loader;
    private readonly ISpeakerRunDataRepository _data;
    private readonly IVerseMappingRepository _originals;
    private readonly IAgentRunRepository _runs;
    private readonly IAgentModelClientFactory _clients;
    private readonly IAgentPromptProvider _prompts;
    private readonly AgentProfiles _profiles;
    private readonly IAiKeyResolver _keys;
    private readonly ILogger<SpeakerRunExecutor> _logger;

    public SpeakerRunExecutor(SpeakerRunRepository repository, SpeakerTagger tagger, SpeakerPackageLoader loader, ISpeakerRunDataRepository data,
        IVerseMappingRepository originals, IAgentRunRepository runs, IAgentModelClientFactory clients, IAgentPromptProvider prompts, IAiKeyResolver keys,
        IConfiguration configuration, ILogger<SpeakerRunExecutor> logger)
    {
        _repository = repository;
        _tagger = tagger;
        _loader = loader;
        _data = data;
        _originals = originals;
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
            await _runs.SetRunStatusUnlessCancelledAsync(runId, AgentRunStatuses.Failed, "Interrupted by shutdown; resume continues with the passages not answered yet.", CancellationToken.None);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Speaker run {RunId} failed", runId);
            await _runs.SetRunStatusUnlessCancelledAsync(runId, AgentRunStatuses.Failed, $"{e.GetType().Name}: {e.Message}", CancellationToken.None);
        }
    }

    private async Task ExecuteAsync(AgentRunRecord run, CancellationToken stop)
    {
        if (_profiles.Find(run.Profile) is not { } profile)
        {
            await FailAsync(run.Id, $"Profile '{run.Profile}' is not configured (AgentMapping:Profiles).");
            return;
        }

        if (await _repository.GetRunAsync(run.Id, CancellationToken.None) is not { } stored)
        {
            await FailAsync(run.Id, "The run has no speaker plan.");
            return;
        }

        var (key, keyError) = await AgentRunKey.ResolveAsync(_keys, _clients, profile, run, token: CancellationToken.None);

        if (key is null)
        {
            await FailAsync(run.Id, keyError);
            return;
        }

        var prompt = _prompts.GetVersion(AgentPromptProvider.SpeakerTagLanguage, run.PromptVersion);

        if (!await _runs.SetRunStatusUnlessCancelledAsync(run.Id, AgentRunStatuses.Running, run.StatusNote, CancellationToken.None))
        {
            return;
        }

        var calibration = stored.Selection == SpeakerRunSelections.Calibration;
        var passages = (await _repository.GetPassagesAsync(run.Id, stop)).Where(p => p.State != "answered").ToList();
        var named = calibration
            ? SpeakerCalibrationSet.Named((await _repository.GetCalibrationDataAsync(stop)).Quotes, passages.Select(p => p.Passage.FromHebRefId))
                .ToDictionary(v => v.HebRefId, v => v.NamedSpeakerIds)
            : [];
        var speakers = await _data.GetSpeakersAsync(stop);
        var spend = new SpeakerRunSpend { Tokens = run.InputTokens + run.OutputTokens, Cost = run.CostUsd };
        var status = AgentRunStatuses.Completed;
        string? stopNote = null;
        var failures = 0;
        var open = passages.ToList();

        while (open.Count > 0 && stopNote is null && status == AgentRunStatuses.Completed)
        {
            stop.ThrowIfCancellationRequested();

            if (await _runs.GetRunStatusAsync(run.Id, CancellationToken.None) == AgentRunStatuses.Cancelled)
            {
                status = AgentRunStatuses.Cancelled;
                break;
            }

            var next = open.Take(SpeakerPackage.MaxTasksPerRequest).ToList();
            var requests = next.Select(p => calibration
                    ? new SpeakerPackageRequest(p.Passage, verses => SpeakerCalibrationSet.Withheld(verses, p.Passage),
                        named.GetValueOrDefault(p.Passage.FromHebRefId) ?? [])
                    : new SpeakerPackageRequest(p.Passage))
                .ToList();
            var loaded = await _loader.LoadAsync(requests, stored.Selection, run.IncludeConfirmed, stop);
            var byTask = new Dictionary<SpeakerRunPassage, SpeakerStoredPassage>();
            var tasks = new List<SpeakerPackageTask>();

            for (var i = 0; i < next.Count; i++)
            {
                if (loaded[i] is { } task)
                {
                    tasks.Add(task);
                    byTask[task.Passage] = next[i];
                }
                else
                {
                    // nothing left to ask, e.g. a person has confirmed the words meanwhile
                    await _repository.SetAnsweredAsync(next[i].Id, new SpeakerPassageResult(), CancellationToken.None);
                    open.Remove(next[i]);
                }
            }

            if (tasks.Count == 0)
            {
                continue;
            }

            tasks = SpeakerPackage.Batches(tasks)[0];
            var ids = tasks.Select(t => byTask[t.Passage].Id).ToHashSet();
            open.RemoveAll(p => ids.Contains(p.Id));

            if (await key.CheckAsync(CancellationToken.None) is { } keyNote)
            {
                status = AgentRunStatuses.Failed;
                stopNote = keyNote;
                break;
            }

            var at = $"{tasks[0].Passage.BibleBookId}:{tasks[0].Passage.Chapter}:{tasks[0].Passage.FromVerse}";
            var batch = new SpeakerBatch(key.Client, profile, prompt, run, tasks, speakers, spend,
                async (input, output) =>
                {
                    if (await _runs.GetRunStatusAsync(run.Id, CancellationToken.None) == AgentRunStatuses.Cancelled)
                    {
                        status = AgentRunStatuses.Cancelled;
                        return false;
                    }

                    if ((run.MaxTokens is { } maxTokens && spend.Tokens + input + output > maxTokens)
                        || (run.MaxCostUsd is { } maxCost && spend.Cost + profile.Cost(run.Model, input, 0, output) > maxCost))
                    {
                        status = AgentRunStatuses.BudgetExceeded;
                        stopNote = $"Stopped before {at}: the next call would exceed a cap. Raise the cap and resume to continue.";
                        return false;
                    }

                    return true;
                },
                async (task, items) =>
                {
                    var passage = byTask[task.Passage];

                    if (calibration)
                    {
                        await _repository.SetAnsweredAsync(passage.Id,
                            new SpeakerPassageResult(task.AskedWords.Count(), Calibration: SpeakerCalibrationScore.Score(task, items)), CancellationToken.None);
                    }
                    else
                    {
                        await _repository.StoreAsync(passage.Id, run, task, items, await OriginalsAsync(task.Passage), CancellationToken.None);
                    }
                });

            try
            {
                await _tagger.AskAsync(batch, stop);
                failures = 0;
                await key.SucceededAsync(CancellationToken.None);
            }
            catch (AgentModelException e)
            {
                failures++;
                _logger.LogWarning("Speaker run {RunId}: call at {Passage} failed ({Kind}, {Status})", run.Id, at, e.Kind, e.StatusCode);
                await _repository.SetFailedAsync(ids, $"{e.Kind}: {e.Message}", CancellationToken.None);

                if (e.Kind is AgentModelErrorKind.Auth)
                {
                    status = AgentRunStatuses.Failed;
                    stopNote = $"Stopped at {at}: {await key.RejectedAsync(e, CancellationToken.None)}";
                }
                else if (e.Kind is AgentModelErrorKind.BadRequest || failures >= MaxConsecutiveFailures)
                {
                    status = AgentRunStatuses.Failed;
                    stopNote = $"Stopped at {at}: {e.Kind}: {e.Message}";
                }
            }
        }

        await FinishAsync(run.Id, calibration, status, stopNote);
    }

    private async Task FinishAsync(int runId, bool calibration, string status, string? stopNote)
    {
        var passages = await _repository.GetPassagesAsync(runId, CancellationToken.None);
        var results = passages.Select(SpeakerRunRepository.ReadResult).OfType<SpeakerPassageResult>().ToList();
        var failed = passages.Count(p => p.State == "failed");
        string summary;

        if (calibration)
        {
            var score = SpeakerCalibrationScore.Add(results.Select(r => r.Calibration).OfType<SpeakerScore>());
            summary = FormattableString.Invariant(
                $"Calibrated {passages.Count(p => p.State == "answered")} of {passages.Count} verses: {SpeakerCalibrationScore.Agreement(score) * 100:0.0} % agreement, {SpeakerCalibrationScore.UnknownShare(score) * 100:0.0} % unknown, {(SpeakerCalibrationScore.Passed(score) ? "passed" : "not passed")}, {failed} passages not answered.");

            // a calibration with verses missing is not the calibration: it does not count until it is resumed
            if (status == AgentRunStatuses.Completed && failed > 0)
            {
                status = AgentRunStatuses.Failed;
                stopNote = "Resume to finish the calibration.";
            }
        }
        else
        {
            summary = $"Proposed {results.Sum(r => r.Proposed)} speeches in {passages.Count} passages, {results.Sum(r => r.Unknown)} unknown, "
                      + $"{results.Sum(r => r.Invalid)} refused, {failed} passages not answered.";
        }

        await _runs.SetRunStatusUnlessCancelledAsync(runId, status, stopNote is null ? summary : $"{summary} {stopNote}", CancellationToken.None);
    }

    private Task FailAsync(int runId, string? note) =>
        _runs.SetRunStatusUnlessCancelledAsync(runId, AgentRunStatuses.Failed, note, CancellationToken.None);

    private Task<IReadOnlyList<ChapterOriginalWordRow>> OriginalsAsync(SpeakerRunPassage passage) =>
        _originals.GetOriginalWordsOfVersesAsync(passage.BibleBookId <= 39,
            Enumerable.Range(passage.FromHebRefId, passage.ToVerse - passage.FromVerse + 1).ToList(), CancellationToken.None);
}
