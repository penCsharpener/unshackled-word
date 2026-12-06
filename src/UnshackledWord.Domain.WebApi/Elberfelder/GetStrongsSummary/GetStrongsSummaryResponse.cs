namespace UnshackledWord.Domain.WebApi.Elberfelder.GetStrongsSummary;

public sealed class GetStrongsSummaryResponse
{
    /// <summary>Normalized request, e.g. "G1577", "G3004" or "H0430G".</summary>
    public string Strongs { get; set; } = string.Empty;

    /// <summary>"greek", "hebrew" or "aramaic".</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>Original word of the first lexicon variant.</summary>
    public string? Lemma { get; set; }

    public string? Transliteration { get; set; }

    /// <summary>English; the distinct variant glosses joined with "; ".</summary>
    public string? Gloss { get; set; }

    /// <summary>Sum of <see cref="ByBook"/> counts.</summary>
    public int OccurrenceCount { get; set; }

    /// <summary>Sum of <see cref="ByBook"/> verse counts (a verse never spans books).</summary>
    public int VerseCount { get; set; }

    /// <summary>Occurrences with at least one non-added Elberfelder word.</summary>
    public int MappedCount { get; set; }

    public int UnmappedCount { get; set; }

    /// <summary>Only books with at least one occurrence, ascending.</summary>
    public List<StrongsBookCountResponse> ByBook { get; set; } = [];

    /// <summary>Every Elberfelder rendering, most used first; <see cref="StrongsRenderingResponse.Key"/> is the filter value of the concordance.</summary>
    public List<StrongsRenderingResponse> Renderings { get; set; } = [];

    /// <summary>Only set when the request matched more than one lexicon key (number given without a letter).</summary>
    public List<StrongsVariantResponse>? Variants { get; set; }

    /// <summary>When the stats snapshot behind the numbers was last refreshed; absent while it was never refreshed (the page then shows live numbers, renderings keyed by form).</summary>
    public DateTime? StatsRefreshedAt { get; set; }

    /// <summary>True while a stats/facts refresh runs on the server (poll until <see cref="StatsRefreshedAt"/> changes).</summary>
    public bool StatsRefreshing { get; set; }

    /// <summary>Snapshot only: when the link-roles backfill was applied; absent = roles incomplete (UI: "Rollen unvollständig"), renderings may still contain auxiliaries and prefixes.</summary>
    public DateTime? LinkRolesAppliedAt { get; set; }

    /// <summary>"unchecked", "links", "primitive", "foreign" or "unknown" (roadmap 0034): the confirmed check only, a proposal counts as unchecked.</summary>
    public string CompositionState { get; set; } = "unchecked";

    /// <summary>Confirmed components of the word ("Gebildet aus") by position; empty (never omitted) when there are none.</summary>
    public List<ComposedOfItemResponse> ComposedOf { get; set; } = [];

    /// <summary>
    /// STEP lexicon description of the entry (roadmap 0036) with its German text; <see cref="StrongsTextResponse.Key"/> is the lexicon key. Absent when the request
    /// matched no single lexicon entry (a number without letter with several variants) or the entry has neither English nor visible German text.
    /// </summary>
    public StrongsTextResponse? LexiconText { get; set; }

    /// <summary>Open Scriptures Strong's dictionary entry of the base number (roadmap 0036) with its German texts; absent when the dictionary has no row.</summary>
    public StrongsDictionaryTextsResponse? Dictionary { get; set; }
}

/// <summary>
/// One English text with its German translation (roadmap 0036). Display rule (the frontend applies it): <see cref="GermanStatus"/> <c>approved</c> = German only;
/// <c>proposed</c> = English and German, the German marked as unapproved AI text; no German = English only. Proposals are only sent to maintainers.
/// </summary>
public sealed class StrongsTextResponse
{
    /// <summary>Strong's key of the text; set on <see cref="GetStrongsSummaryResponse.LexiconText"/> only (dictionary parts: <see cref="StrongsDictionaryTextsResponse.Key"/>).</summary>
    public string? Key { get; set; }

    /// <summary>Plain text, no markup; lines separated by <c>\n</c> (the lexicon's <c>&lt;br&gt;</c>). Lexicon text shortened to 3000 characters.</summary>
    public string? English { get; set; }

    /// <summary>True when <see cref="English"/> was shortened.</summary>
    public bool? EnglishTruncated { get; set; }

    /// <summary>Plain German text: the approved one, for maintainers the proposal when nothing is approved.</summary>
    public string? German { get; set; }

    /// <summary><c>approved</c> or <c>proposed</c>; absent when <see cref="German"/> is.</summary>
    public string? GermanStatus { get; set; }

    /// <summary><c>ai</c> or <c>human</c>; absent when <see cref="German"/> is.</summary>
    public string? GermanSource { get; set; }

    /// <summary>True when the English text changed since <see cref="German"/> was translated (stored source hash differs).</summary>
    public bool? GermanOutdated { get; set; }

    /// <summary>Maintainers only: an approved text is shown and a newer proposal waits for review.</summary>
    public bool? ProposalPending { get; set; }

    /// <summary>Maintainers only, with <see cref="ProposalPending"/>: the waiting proposal, to compare with the approved <see cref="German"/>.</summary>
    public string? ProposedGerman { get; set; }
}

/// <summary>The Open Scriptures Strong's dictionary row of a base number (G1521, H1254) with the German text of each part (roadmap 0036).</summary>
public sealed class StrongsDictionaryTextsResponse
{
    /// <summary>Dictionary key: base number without letter.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>"from G1519 (εἰς) and G71 (ἄγω);"</summary>
    public StrongsTextResponse? Derivation { get; set; }

    /// <summary>Strong's definition.</summary>
    public StrongsTextResponse? StrongsDef { get; set; }

    /// <summary>KJV renderings.</summary>
    public StrongsTextResponse? KjvDef { get; set; }
}

public sealed class ComposedOfItemResponse
{
    public int Position { get; set; }

    /// <summary>"prefix", "stem", "compoundPart", "derivedFrom", "root", "borrowedFrom" or "variantOf".</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>"wahrscheinlich"; absent when false.</summary>
    public bool? Hedged { get; set; }

    /// <summary>"G1909"; absent when only a form is known.</summary>
    public string? Strongs { get; set; }

    /// <summary>"ἀ-" or Hebrew root letters; set when no Strong's number is known.</summary>
    public string? Form { get; set; }

    public string? Lemma { get; set; }
    public string? Transliteration { get; set; }
    public string? Gloss { get; set; }

    /// <summary>From the stats snapshot (live fallback as the summary); 0 for forms.</summary>
    public int OccurrenceCount { get; set; }

    public int VerseCount { get; set; }

    /// <summary>"text-parse", "vocab", "ai" or "human".</summary>
    public string Source { get; set; } = string.Empty;
}

public sealed class StrongsBookCountResponse
{
    public int BibleBookId { get; set; }
    public int Count { get; set; }
    public int VerseCount { get; set; }
}

public sealed class StrongsRenderingResponse
{
    /// <summary>Snapshot: the German lemma (most frequent spelling); live fallback: the most frequent form.</summary>
    public string Word { get; set; } = string.Empty;

    /// <summary>Lower-cased lemma (snapshot) or form (fallback); the filter value of the concordance.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Part of speech of the German lemma ("VERB", "NOUN" ...); absent in the live fallback and for words without morphology. The same lemma with two PoS is two rows.</summary>
    public string? Pos { get; set; }

    public int Count { get; set; }

    /// <summary>
    /// Snapshot only: source morpheme instances rendered only through unit links ("rendered, no own lemma", e.g. the article in "zum");
    /// <see cref="Word"/> and <see cref="Key"/> are empty then. Keys of several heads are the head lemmas space-joined ("zur antwort geben").
    /// </summary>
    public bool NoOwnLemma { get; set; }
}

public sealed class StrongsVariantResponse
{
    public string Strongs { get; set; } = string.Empty;
    public string Lemma { get; set; } = string.Empty;
    public string? Transliteration { get; set; }
    public string? Gloss { get; set; }
    public int Count { get; set; }
}
