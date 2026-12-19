using System.Text.Json;
using Microsoft.Extensions.Logging;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.GrammarForms.FormFill;

namespace UnshackledWord.Infrastructure.GrammarForms.FormFill;

/// <summary>Outcome of one slot: <see cref="Kind"/> is <c>proposed</c> (stored) or one of <see cref="FormFillItemKind"/> (reported, not stored).</summary>
public sealed record FormFillItemResult(string LemmaKey, string Code, string Kind, string? Form, string? Reason)
{
    public const string Proposed = "proposed";

    public bool IsProposed => Kind == Proposed;
}

public sealed record FormFillCallResult(IReadOnlyList<FormFillItemResult> Items, long Tokens, decimal Cost);

/// <summary>
/// One lemma group of roadmap 0037.11: asks the model for one form per empty slot (one call; the slots the validator rejects are asked once more with the problem listed),
/// checks the answer with <see cref="FormFillValidator"/> and stores the accepted forms as <c>proposed</c> AI additions with the run id. <c>null</c> answers, rejected,
/// missing and extra answers are reported, never stored (precision over coverage).
/// </summary>
public sealed class FormFiller
{
    private readonly IFormFillRepository _additions;
    private readonly IAgentRunRepository _runs;
    private readonly ILogger<FormFiller> _logger;

    public FormFiller(IFormFillRepository additions, IAgentRunRepository runs, ILogger<FormFiller> logger)
    {
        _additions = additions;
        _runs = runs;
        _logger = logger;
    }

    /// <exception cref="AgentModelException">The provider call failed; the tokens of earlier calls of this group are already booked on the run.</exception>
    public async Task<FormFillCallResult> FillAsync(IAgentModelClient client, AgentProfile profile, AgentPrompt prompt, AgentRunRecord run, FormFillGroupPlan plan, CancellationToken token)
    {
        var pending = plan.Slots.Select(s => (Slot: s, Problem: (string?)null)).ToList();
        var results = new List<FormFillItemResult>();
        var extras = new Dictionary<string, FormFillExtra>(StringComparer.Ordinal);
        long tokens = 0;
        decimal cost = 0;

        for (var attempt = 0; attempt <= 1 && pending.Count > 0; attempt++)
        {
            var result = await client.CompleteAsync(new AgentModelRequest
            {
                Model = run.Model,
                StaticPrefix = prompt.StaticPrefix,
                PackageJson = FormFillPackage.UserMessage(FormFillPackage.Build(plan, pending)),
                JsonSchema = AgentAnswerSchema.FormFillJson,
                MaxOutputTokens = profile.MaxOutputTokens,
            }, token);

            var callCost = profile.Cost(run.Model, result.InputTokens, result.CachedInputTokens, result.OutputTokens);
            await _runs.AddRunUsageAsync(run.Id, result.InputTokens, result.CachedInputTokens, result.OutputTokens, callCost, CancellationToken.None);
            tokens += result.InputTokens + result.OutputTokens;
            cost += callCost;

            List<FormFillAnswer> answers;

            try
            {
                answers = FormFillPackage.Parse(result.Json);
            }
            catch (JsonException)
            {
                answers = [];
            }

            var check = FormFillValidator.Check(plan, pending.Select(p => p.Slot).ToList(), answers);

            foreach (var extra in check.Extras)
            {
                extras.TryAdd(extra.Code, extra);
            }

            var retry = new List<(FormFillSlot Slot, string? Problem)>();

            foreach (var verdict in check.Verdicts)
            {
                var code = verdict.Slot.Code;

                switch (verdict.Outcome)
                {
                    case FormFillOutcome.Accepted:
                        if (await _additions.AddProposalAsync(plan.LemmaKey, verdict.Candidate!, run.Id, run.AiUserId, CancellationToken.None))
                        {
                            results.Add(new FormFillItemResult(plan.LemmaKey, code, FormFillItemResult.Proposed, verdict.Candidate!.Form, null));
                        }
                        else
                        {
                            results.Add(new FormFillItemResult(plan.LemmaKey, code, FormFillItemKind.Rejected, verdict.Form, FormFillValidator.Duplicate));
                        }

                        break;
                    case FormFillOutcome.Null:
                        results.Add(new FormFillItemResult(plan.LemmaKey, code, FormFillItemKind.Null, null, null));

                        break;
                    case FormFillOutcome.Rejected when attempt == 0:
                        retry.Add((verdict.Slot, verdict.Reason));

                        break;
                    default:
                        _logger.LogInformation("Form fill {LemmaKey} {Code} rejected: {Reason}", plan.LemmaKey, code, verdict.Reason);
                        results.Add(new FormFillItemResult(plan.LemmaKey, code, FormFillItemKind.Rejected, verdict.Form, verdict.Reason));

                        break;
                }
            }

            pending = retry;
        }

        var asked = plan.Slots.Select(s => s.Code).ToHashSet(StringComparer.Ordinal);
        results.AddRange(extras.Values
            .Where(e => !asked.Contains(e.Code))
            .Select(e => new FormFillItemResult(plan.LemmaKey, e.Code, FormFillItemKind.Extra, null, e.Reason)));

        return new FormFillCallResult(results, tokens, cost);
    }
}
