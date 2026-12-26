using Microsoft.Extensions.Logging;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Features.Speakers.AiRun;

namespace UnshackledWord.Infrastructure.Speakers.AiRun;

/// <summary>What a run has used so far; a call that fails adds to it too.</summary>
public sealed class SpeakerRunSpend
{
    public long Tokens { get; set; }
    public decimal Cost { get; set; }
}

/// <summary>One batch of a run: the client, what decides about the next request and where an answered task goes.</summary>
public sealed record SpeakerBatch(
    IAgentModelClient Client,
    AgentProfile Profile,
    AgentPrompt Prompt,
    AgentRunRecord Run,
    IReadOnlyList<SpeakerPackageTask> Tasks,
    IReadOnlyCollection<SpeakerRow> Speakers,
    SpeakerRunSpend Spend,
    Func<long, long, Task<bool>> MayCall,
    Func<SpeakerPackageTask, IReadOnlyList<SpeakerAnswerItem>, Task> Answered);

/// <summary>
/// One batch of roadmap 0041.8b: one request for its tasks, and one retry for the refused and missing ones, in two halves when the answer was no JSON.
/// Valid tasks are handed over at once. <see cref="SpeakerBatch.MayCall"/> (estimated input and output tokens) is asked before every request.
/// </summary>
public sealed class SpeakerTagger
{
    private readonly IAgentRunRepository _runs;
    private readonly ILogger<SpeakerTagger> _logger;

    public SpeakerTagger(IAgentRunRepository runs, ILogger<SpeakerTagger> logger)
    {
        _runs = runs;
        _logger = logger;
    }

    /// <exception cref="AgentModelException">A provider call failed (not a broken answer); its usage is booked already.</exception>
    public async Task AskAsync(SpeakerBatch batch, CancellationToken token)
    {
        var requests = batch.Tasks.Select((t, i) => new SpeakerRequestTask($"{i + 1}", t)).ToList();

        if (await CallAsync(batch, requests, false, token) is not { } first)
        {
            return;
        }

        var retry = first.Retry();
        if (retry.Count == 0)
        {
            return;
        }

        var parts = first.Unreadable && retry.Count > 1
            ? [retry.Take((retry.Count + 1) / 2).ToList(), retry.Skip((retry.Count + 1) / 2).ToList()]
            : new List<List<SpeakerRequestTask>> { retry.ToList() };

        foreach (var part in parts)
        {
            if (await CallAsync(batch, part, true, token) is null)
            {
                return;
            }
        }
    }

    // null: the request was not made
    private async Task<SpeakerAnswerCheck?> CallAsync(SpeakerBatch batch, IReadOnlyList<SpeakerRequestTask> requests, bool final, CancellationToken token)
    {
        var message = SpeakerPackage.UserMessage(SpeakerPackage.Json(requests));
        var input = SpeakerPackage.EstimateTokens(batch.Prompt.StaticPrefix) + SpeakerPackage.EstimateTokens(message);
        var output = SpeakerPackage.EstimateOutputTokens(requests.Select(r => r.Task).ToList());

        if (!await batch.MayCall(input, output))
        {
            return null;
        }

        string answer;

        try
        {
            var result = await batch.Client.CompleteAsync(new AgentModelRequest
            {
                Model = batch.Run.Model,
                StaticPrefix = batch.Prompt.StaticPrefix,
                PackageJson = message,
                JsonSchema = AgentAnswerSchema.SpeakerTagJson,
                MaxOutputTokens = batch.Profile.MaxOutputTokens,
            }, token);

            await BookAsync(batch, result.InputTokens, result.CachedInputTokens, result.OutputTokens);
            answer = result.Json;
        }
        catch (AgentModelException e)
        {
            await BookAsync(batch, e.InputTokens, e.CachedInputTokens, e.OutputTokens);

            if (e.Kind != AgentModelErrorKind.SchemaFailure)
            {
                throw;
            }

            answer = string.Empty;
        }

        var check = SpeakerAnswerValidator.Check(requests, answer, batch.Speakers, final);
        _logger.LogDebug("Speaker run {RunId}: answer {Answer}", batch.Run.Id, answer);

        foreach (var task in check.Tasks.Where(t => final || t.Accepted))
        {
            await batch.Answered(task.Request.Task, task.Items);
        }

        return check;
    }

    private async Task BookAsync(SpeakerBatch batch, long input, long cached, long output)
    {
        var cost = batch.Profile.Cost(batch.Run.Model, input, cached, output);
        await _runs.AddRunUsageAsync(batch.Run.Id, input, cached, output, cost, CancellationToken.None);
        batch.Spend.Tokens += input + output;
        batch.Spend.Cost += cost;
    }
}
