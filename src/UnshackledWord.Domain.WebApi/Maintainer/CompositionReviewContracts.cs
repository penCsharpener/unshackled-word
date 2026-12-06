namespace UnshackledWord.Domain.WebApi.Maintainer;

/// <summary>A part as the maintainer sends it (the same shape as the AI answer): a lexicon key or a form without an entry, its kind and the hedge. The position is the order in the list.</summary>
public sealed class CompositionPartInput
{
    /// <summary><c>prefix</c>, <c>stem</c>, <c>compoundPart</c>, <c>derivedFrom</c>, <c>root</c>, <c>borrowedFrom</c> or <c>variantOf</c>.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Strong's key of the component (<c>G1909</c>); omit when only a <see cref="Form"/> is known.</summary>
    public string? Key { get; set; }

    /// <summary>A Greek prefix form from the closed table (<c>ἀ-</c>) or Hebrew root letters; omit when a <see cref="Key"/> is given.</summary>
    public string? Form { get; set; }

    /// <summary>"wahrscheinlich".</summary>
    public bool Hedged { get; set; }
}

/// <summary>A stored part of a set, with the component's lexicon entry when the key is in the lexicon.</summary>
public sealed class CompositionPartDto
{
    public int Position { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string? Key { get; set; }
    public string? Form { get; set; }
    public bool Hedged { get; set; }
    public string? Lemma { get; set; }
    public string? Transliteration { get; set; }
    public string? Gloss { get; set; }
}

/// <summary>One set of an entry: its check row (outcome, source, note, run, user) and its parts. <see cref="Parts"/> is empty unless the outcome is <c>links</c>.</summary>
public sealed class CompositionSetDto
{
    /// <summary><c>confirmed</c> or <c>proposed</c>.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary><c>links</c>, <c>primitive</c>, <c>foreign</c> or <c>unknown</c>.</summary>
    public string Outcome { get; set; } = string.Empty;

    /// <summary><c>text-parse</c>, <c>vocab</c>, <c>ai</c> or <c>human</c>.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>AI reason or maintainer note.</summary>
    public string? Note { get; set; }

    /// <summary>Always <c>high</c> on a proposal: the model's <c>low</c> answers are flagged in the run report and never stored. Omitted on a confirmed set.</summary>
    public string? Confidence { get; set; }

    public int? AgentRunId { get; set; }
    public int? UserId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<CompositionPartDto> Parts { get; set; } = [];
}

/// <summary>An entry for the editor and the review: its lexicon data, the public state and both sets (either may be null).</summary>
public sealed class CompositionEntryResponse
{
    public string Key { get; set; } = string.Empty;
    public string? Lemma { get; set; }
    public string? Transliteration { get; set; }
    public string? Gloss { get; set; }

    /// <summary><c>greek</c>, <c>hebrew</c> or <c>aramaic</c>; null when the key is not in the lexicon.</summary>
    public string? Language { get; set; }

    /// <summary>The public state: <c>unchecked</c> (also with only a proposal), <c>links</c>, <c>primitive</c>, <c>foreign</c> or <c>unknown</c>.</summary>
    public string State { get; set; } = string.Empty;

    public CompositionSetDto? Confirmed { get; set; }
    public CompositionSetDto? Proposed { get; set; }
}

public sealed class GetCompositionEntryRequest
{
    /// <summary>Strong's key as in the lexicon (<c>G0094</c>, <c>H1254A</c>); route value.</summary>
    public string Strongs { get; set; } = string.Empty;
}

/// <summary>The English lexicon texts of one entry for the review dialog: the STEP lexicon text (markup stripped) and the Open Scriptures Strong's dictionary row of its base number.</summary>
public sealed class CompositionLexiconTextResponse
{
    public string Key { get; set; } = string.Empty;

    /// <summary>STEP lexicon text without markup, shortened to <c>CompositionReviewService.MaxDefinitionLength</c>; null when the lexicon has none.</summary>
    public string? Definition { get; set; }

    /// <summary>True when <see cref="Definition"/> was shortened.</summary>
    public bool? DefinitionTruncated { get; set; }

    /// <summary>Strong's dictionary (Open Scriptures): the derivation phrase, e.g. "from G0001 (as a negative particle) and G1343".</summary>
    public string? Derivation { get; set; }

    /// <summary>Strong's dictionary: the short definition.</summary>
    public string? StrongsDef { get; set; }

    /// <summary>Strong's dictionary: the KJV renderings.</summary>
    public string? KjvDef { get; set; }
}

/// <summary>Saves a <c>human</c> set, confirmed at once. It replaces the confirmed set and discards a proposal of the key. Same shape as the AI answer.</summary>
public sealed class PutCompositionEntryRequest
{
    /// <summary>Route value.</summary>
    public string Strongs { get; set; } = string.Empty;

    /// <summary><c>links</c>, <c>primitive</c>, <c>foreign</c> or <c>unknown</c>.</summary>
    public string Outcome { get; set; } = string.Empty;

    /// <summary>The parts in reading order; required (at least one) for <c>links</c>, empty otherwise.</summary>
    public List<CompositionPartInput> Parts { get; set; } = [];

    /// <summary>Optional maintainer note (at most 300 characters), never exported.</summary>
    public string? Note { get; set; }
}

public sealed class ListCompositionProposalsRequest
{
    /// <summary><c>greek</c>, <c>hebrew</c> or <c>aramaic</c>; omitted = all.</summary>
    public string? Lang { get; set; }

    /// <summary>Agent run id; omitted = every run.</summary>
    public int? RunId { get; set; }

    /// <summary>Only <c>high</c> is accepted (every stored proposal is high: low answers are flagged, not written); omitted = no filter.</summary>
    public string? Confidence { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}

public sealed class ListCompositionProposalsResponse
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }

    /// <summary>Entries with a proposal, by key, each with the confirmed set beside it.</summary>
    public List<CompositionEntryResponse> Entries { get; set; } = [];
}

/// <summary>Confirms the proposals of <see cref="Keys"/>, or in bulk of a run (<see cref="RunId"/> + <see cref="Confidence"/> <c>high</c>).</summary>
public sealed class ConfirmCompositionProposalsRequest
{
    public List<string>? Keys { get; set; }

    /// <summary>Bulk: every proposal of this run. Needs <see cref="Confidence"/> = <c>high</c>.</summary>
    public int? RunId { get; set; }

    public string? Confidence { get; set; }

    /// <summary>Explicit "Menschliche Fassung ersetzen": allows confirming over a <c>human</c> set. Only with exactly one key; a bulk confirm never replaces a human set.</summary>
    public bool ReplaceHuman { get; set; }
}

public sealed class RejectCompositionProposalsRequest
{
    public List<string> Keys { get; set; } = [];
}

/// <summary>A key a confirm or reject left alone, with the reason.</summary>
public sealed class CompositionReviewSkip
{
    public string Key { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
}

/// <summary>Result of a confirm or reject: the keys done, the keys skipped (no proposal, human set, cycle) and, for an explicit key list, the new state of each done entry so the list can update one row.</summary>
public sealed class CompositionReviewResponse
{
    public List<string> Done { get; set; } = [];
    public List<CompositionReviewSkip> Skipped { get; set; } = [];

    /// <summary>The new state of the done entries; empty for a run bulk confirm (the response stays small).</summary>
    public List<CompositionEntryResponse> Entries { get; set; } = [];
}
