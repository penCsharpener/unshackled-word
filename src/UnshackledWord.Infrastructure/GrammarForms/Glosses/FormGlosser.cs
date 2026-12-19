using System.Text.Json;
using Microsoft.Extensions.Logging;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.GrammarForms.Glosses;

namespace UnshackledWord.Infrastructure.GrammarForms.Glosses;

/// <summary>Outcome of one code: proposed (stored) or rejected (not stored, with the broken rule). <see cref="Extra"/> marks an answered code that was not asked.</summary>
public sealed record FormGlossItemResult(string LemmaKey, string Code, string Suffix, bool Proposed, string? Reason, bool Extra = false);

public sealed record FormGlossCallResult(IReadOnlyList<FormGlossItemResult> Items, long Tokens, decimal Cost);

/// <summary>
/// One lemma group of roadmap 0037.7: asks the model for one German gloss per code (one call; the codes the validator rejects are asked once more with the problem
/// listed), checks the answer with <see cref="FormGlossValidator"/> and stores the accepted glosses as <c>proposed</c> AI rows with the run id. Rejected, missing
/// and extra answers are not stored (precision over coverage).
/// </summary>
public sealed class FormGlosser
{
    private readonly IFormGlossRepository _glosses;
    private readonly IAgentRunRepository _runs;
    private readonly ILogger<FormGlosser> _logger;

    public FormGlosser(IFormGlossRepository glosses, IAgentRunRepository runs, ILogger<FormGlosser> logger)
    {
        _glosses = glosses;
        _runs = runs;
        _logger = logger;
    }

    /// <exception cref="AgentModelException">The provider call failed; the tokens of earlier calls of this group are already booked on the run.</exception>
    public async Task<FormGlossCallResult> GlossAsync(IAgentModelClient client, AgentProfile profile, AgentPrompt prompt, AgentRunRecord run, FormGlossGroupPlan plan,
        CancellationToken token)
    {
        var pending = plan.Codes.Select(c => (Code: c, Problem: (string?)null)).ToList();
        var results = new List<FormGlossItemResult>();
        var extras = new Dictionary<string, FormGlossExtra>(StringComparer.Ordinal);
        long tokens = 0;
        decimal cost = 0;

        for (var attempt = 0; attempt <= 1 && pending.Count > 0; attempt++)
        {
            var result = await client.CompleteAsync(new AgentModelRequest
            {
                Model = run.Model,
                StaticPrefix = prompt.StaticPrefix,
                PackageJson = FormGlossPackage.UserMessage(FormGlossPackage.Build(plan, pending)),
                JsonSchema = AgentAnswerSchema.FormGlossJson,
                MaxOutputTokens = profile.MaxOutputTokens,
            }, token);

            var callCost = profile.Cost(run.Model, result.InputTokens, result.CachedInputTokens, result.OutputTokens);
            await _runs.AddRunUsageAsync(run.Id, result.InputTokens, result.CachedInputTokens, result.OutputTokens, callCost, CancellationToken.None);
            tokens += result.InputTokens + result.OutputTokens;
            cost += callCost;

            List<FormGlossAnswer> answers;

            try
            {
                answers = FormGlossPackage.Parse(result.Json);
            }
            catch (JsonException)
            {
                answers = [];
            }

            var check = FormGlossValidator.Check(pending.Select(p => p.Code).ToList(), answers);

            foreach (var extra in check.Extras)
            {
                extras.TryAdd(extra.Code + "|" + extra.Suffix, extra);
            }

            var retry = new List<(FormGlossCode Code, string? Problem)>();

            foreach (var verdict in check.Verdicts)
            {
                if (verdict.Ok)
                {
                    await _glosses.UpsertProposalAsync(
                        new FormGlossProposal(plan.LemmaKey, verdict.Code.Code, verdict.Code.Suffix, verdict.Gloss!, run.Id, run.AiUserId), CancellationToken.None);
                    results.Add(new FormGlossItemResult(plan.LemmaKey, verdict.Code.Code, verdict.Code.Suffix, true, null));
                }
                else if (attempt == 0)
                {
                    retry.Add((verdict.Code, verdict.Reason));
                }
                else
                {
                    _logger.LogInformation("Form gloss {LemmaKey} {Code} rejected: {Reason}", plan.LemmaKey, verdict.Code.Id, verdict.Reason);
                    results.Add(new FormGlossItemResult(plan.LemmaKey, verdict.Code.Code, verdict.Code.Suffix, false, verdict.Reason));
                }
            }

            pending = retry;
        }

        // an extra code is reported once, unless it was asked after all (a code answered under a wrong suffix is reported by its own verdict)
        var asked = plan.Codes.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        results.AddRange(extras.Values
            .Where(e => !asked.Contains(e.Suffix.Length == 0 ? e.Code : e.Code + "|" + e.Suffix))
            .Select(e => new FormGlossItemResult(plan.LemmaKey, e.Code, e.Suffix, false, e.Reason, Extra: true)));

        return new FormGlossCallResult(results, tokens, cost);
    }
}
