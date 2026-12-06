using System.Text.Json;
using Microsoft.Extensions.Logging;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.StrongsGerman;

namespace UnshackledWord.Infrastructure.StrongsGerman;

/// <summary>Outcome of one text: <see cref="Proposed"/> (stored) or <see cref="Rejected"/> (not stored, with the broken rule).</summary>
public sealed record StrongsGermanItemResult(string Key, string Kind, bool Proposed, string? Reason);

public sealed record StrongsGermanCallResult(IReadOnlyList<StrongsGermanItemResult> Items, long Tokens, decimal Cost);

/// <summary>
/// One entry of roadmap 0036.2: asks the model for the German texts of an entry (one call; the texts the validator rejects are asked once more with the problem listed),
/// checks every answer with <see cref="StrongsGermanValidator"/> and stores the accepted ones as <c>proposed</c> rows (source <c>ai</c>, hash of the English text, model, run).
/// A rejected or missing answer is not stored (precision over coverage). Shared by the on-demand translation and the bulk run.
/// </summary>
public sealed class StrongsGermanTranslator
{
    private readonly IStrongsGermanTextRepository _texts;
    private readonly IAgentRunRepository _runs;
    private readonly ILogger<StrongsGermanTranslator> _logger;

    public StrongsGermanTranslator(IStrongsGermanTextRepository texts, IAgentRunRepository runs, ILogger<StrongsGermanTranslator> logger)
    {
        _texts = texts;
        _runs = runs;
        _logger = logger;
    }

    /// <exception cref="AgentModelException">The provider call failed; the tokens of earlier calls of this entry are already booked on the run.</exception>
    public async Task<StrongsGermanCallResult> TranslateAsync(IAgentModelClient client, AgentProfile profile, AgentPrompt prompt, AgentRunRecord run, string entryKey,
        IReadOnlyList<StrongsGermanSource> sources, CancellationToken token)
    {
        var pending = sources.Select(s => (Source: s, Problem: (string?)null)).ToList();
        var results = new List<StrongsGermanItemResult>();
        long tokens = 0;
        decimal cost = 0;

        for (var attempt = 0; attempt <= 1 && pending.Count > 0; attempt++)
        {
            var result = await client.CompleteAsync(new AgentModelRequest
            {
                Model = run.Model,
                StaticPrefix = prompt.StaticPrefix,
                PackageJson = StrongsGermanPackage.UserMessage(StrongsGermanPackage.Build(entryKey, pending)),
                JsonSchema = AgentAnswerSchema.StrongsGermanJson,
                MaxOutputTokens = profile.MaxOutputTokens,
            }, token);

            var callCost = profile.Cost(run.Model, result.InputTokens, result.CachedInputTokens, result.OutputTokens);
            await _runs.AddRunUsageAsync(run.Id, result.InputTokens, result.CachedInputTokens, result.OutputTokens, callCost, CancellationToken.None);
            tokens += result.InputTokens + result.OutputTokens;
            cost += callCost;

            Dictionary<string, string> answers;

            try
            {
                answers = StrongsGermanPackage.Parse(result.Json);
            }
            catch (JsonException)
            {
                answers = [];
            }

            var retry = new List<(StrongsGermanSource Source, string? Problem)>();

            foreach (var (source, _) in pending)
            {
                var verdict = answers.TryGetValue(source.Kind, out var german)
                    ? StrongsGermanValidator.Check(source.English, german)
                    : new StrongsGermanVerdict(null, "No answer for this text.");

                if (verdict.Ok)
                {
                    await _texts.UpsertProposalAsync(
                        new StrongsGermanTextProposal(source.Key, source.Kind, verdict.Text!, UnshackledWord.Domain.Models.Dbo.StrongsGerman.StrongsGermanText.SourceAi, source.SourceHash, run.Model, run.Id, run.AiUserId),
                        CancellationToken.None);
                    results.Add(new StrongsGermanItemResult(source.Key, source.Kind, true, null));
                }
                else if (attempt == 0)
                {
                    retry.Add((source, verdict.Reason));
                }
                else
                {
                    _logger.LogInformation("German Strong's text {Key}/{Kind} rejected: {Reason}", source.Key, source.Kind, verdict.Reason);
                    results.Add(new StrongsGermanItemResult(source.Key, source.Kind, false, verdict.Reason));
                }
            }

            pending = retry;
        }

        return new StrongsGermanCallResult(results, tokens, cost);
    }
}
