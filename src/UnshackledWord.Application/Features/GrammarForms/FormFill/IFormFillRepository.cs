namespace UnshackledWord.Application.Features.GrammarForms.FormFill;

/// <summary>Writes of the <c>form-fill</c> mode (roadmap 0037.11).</summary>
public interface IFormFillRepository
{
    /// <summary>
    /// Stores the candidate as a <c>proposed</c> AI addition with the run id and <c>Source = "KI-Lauf {runId}"</c>. Never touches an existing row (a confirmed, proposed or
    /// rejected addition of the same form stays); false when the same form was stored in the meantime. Nothing reaches <c>LemmaForms</c>.
    /// </summary>
    Task<bool> AddProposalAsync(string lemmaKey, GrammarFormAdditionCandidate candidate, int agentRunId, int aiUserId, CancellationToken token = default);

    /// <summary>Records a report item (kind null, rejected or extra) of a run; the same slot twice keeps the last.</summary>
    Task SetItemAsync(int runId, string lemmaKey, string code, string kind, string? form, string? reason, CancellationToken token = default);
}
