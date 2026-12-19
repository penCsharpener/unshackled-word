namespace UnshackledWord.Application.Features.GrammarForms.Glosses;

/// <summary>Writes of the <c>form-gloss</c> runs (roadmap 0037.7): proposals and the rejected answers of the run report.</summary>
public interface IFormGlossRepository
{
    /// <summary>Writes a proposed AI gloss; a confirmed or human gloss of the same lemma group × code × suffix is never changed. True when a row was written.</summary>
    Task<bool> UpsertProposalAsync(FormGlossProposal proposal, CancellationToken token = default);

    /// <summary>Lists a rejected answer in the run report (<c>LemmaFormGlossRunItems</c>).</summary>
    Task SetItemAsync(int runId, string lemmaKey, string code, string suffix, string reason, CancellationToken token = default);
}
