using UnshackledWord.Domain.WebApi.PlaceLocations;

namespace UnshackledWord.Domain.WebApi.Elberfelder.GetWordDetail;

/// <summary>Mirrors <c>GetWordDetailResponse</c> in <c>src/UnshackledWord.Web/src/lib/bible/types.ts</c>. Null properties are omitted by the serializer.</summary>
public sealed class GetWordDetailResponse
{
    public int WordId { get; set; }
    public string WordInContext { get; set; } = default!;
    public int PositionInVerse { get; set; }
    public string? GermanLemma { get; set; }
    /// <summary>true or null (never false), so the property is omitted for normal words.</summary>
    public bool? IsAddedWord { get; set; }
    public List<OriginalReadingResponse> Readings { get; set; } = [];

    /// <summary>Only for words of a revision variant (<c>GET api/revision/wordDetail</c>): what this word is relative to Elb1871.</summary>
    public RevisionWordInfoResponse? Revision { get; set; }
    public MappingProvenanceResponse? Mapping { get; set; }
    public List<CoMappedWordResponse>? CoMappedWords { get; set; }
    public List<string>? Hints { get; set; }
    /// <summary>TSK (Treasury of Scripture Knowledge, public domain) cross references of the word's verse: hidden ones dropped, highlighted first, then TSK order. Verse level, not word level. Omitted when empty.</summary>
    public List<CrossReferenceResponse>? CrossReferences { get; set; }
    /// <summary>true or null (never false): the verse has more cross references than <see cref="CrossReferences"/> lists.</summary>
    public bool? CrossReferencesTruncated { get; set; }
}

/// <summary>A target verse or verse range in Elberfelder (Hebrew) numbering. Ranges stay within one chapter.</summary>
public sealed class CrossReferenceResponse
{
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
    public int Verse { get; set; }
    /// <summary>Last verse of a range in the same chapter; omitted for a single verse.</summary>
    public int? EndVerse { get; set; }
    /// <summary>English KJV keyword of the TSK entry; only set by the chapter endpoint, not shown in the UI yet.</summary>
    public string? Keyword { get; set; }
    /// <summary>Curation (roadmap 0024.3): <c>highlight</c> (sorted first) or <c>hide</c> (only in the curators' chapter view with <c>includeHidden</c>); omitted when neutral.</summary>
    public string? Rating { get; set; }
    /// <summary>Curator comment, plain text (max 500 characters); omitted when there is none.</summary>
    public string? Comment { get; set; }
    /// <summary><c>added</c> for a link a curator added (roadmap 0024.4, listed after the TSK links of its verse); omitted for TSK links.</summary>
    public string? Origin { get; set; }
    /// <summary>Word link in the source verse (roadmap 0024.5); omitted when the link is not attached to a word.</summary>
    public UnshackledWord.Domain.WebApi.Tsk.TskWordResponse? Word { get; set; }
    /// <summary>
    /// Only in the chapter cross references, only for the logged-in author (roadmap 0024.6): their own pending proposal for this link (full desired
    /// state). A proposed new link appears as a ref with <c>origin</c> <c>added</c>, no current rating/comment/word and this property, last in its verse.
    /// </summary>
    public UnshackledWord.Domain.WebApi.Tsk.TskPendingProposalResponse? PendingProposal { get; set; }
}

public sealed class OriginalReadingResponse
{
    public int StepWordId { get; set; }
    public string Language { get; set; } = default!;
    public int PositionInVerse { get; set; }
    public string? GermanWordPart { get; set; }
    public string Original { get; set; } = default!;
    public string? Transliteration { get; set; }
    public string? Lemma { get; set; }
    public string Strongs { get; set; } = default!;
    public string? Gloss { get; set; }
    public string? ContextGloss { get; set; }
    public MorphologyResponse? Morphology { get; set; }
    public List<MorphemeResponse>? Morphemes { get; set; }
    public LexiconSummaryResponse? Lexicon { get; set; }
    /// <summary>Uses of this root Strong's number in its testament (NT for Greek, OT for Hebrew/Aramaic).</summary>
    public int? OccurrenceCount { get; set; }
    /// <summary>Top Elberfelder renderings of this Strong's number, most used first.</summary>
    public List<RenderingResponse>? Renderings { get; set; }
    public List<int>? SharedWithWordIds { get; set; }
    /// <summary>STEP person or place behind this proper noun, matched by Strong's number.</summary>
    public NamedEntityResponse? Entity { get; set; }

    /// <summary>Greek readings only (roadmap 0025): which text editions have this word. Omitted when the word is in every main edition without an order shift.</summary>
    public ReadingEditionsResponse? Editions { get; set; }

    /// <summary>
    /// Hebrew/Aramaic readings only (roadmap 0043.4): the certain Septuagint equivalents. Admin/Maintainer only until the hand check of the sample is
    /// done; omitted for everyone else and when nothing is certain (which does not mean "not translated").
    /// </summary>
    public LxxEquivalentsResponse? Lxx { get; set; }
}

public sealed class LxxEquivalentsResponse
{
    /// <summary><c>confirmed</c> (our own confirmed links) or <c>macula</c> (MACULA Hebrew, CC BY 4.0, not checked by us).</summary>
    public string Source { get; set; } = default!;

    /// <summary><c>macula</c>: one item per morpheme with a result, in Hebrew order. <c>confirmed</c>: one per linked Greek word, in Greek order.</summary>
    public List<LxxEquivalentResponse> Items { get; set; } = [];
}

public sealed class LxxEquivalentResponse
{
    /// <summary>The Hebrew morpheme; omitted for <c>confirmed</c>, whose links are per word.</summary>
    public string? Original { get; set; }

    /// <summary>Swete's spelling without punctuation (book openings are printed in capitals: ΕΝ ΑΡΧΗ).</summary>
    public string Greek { get; set; } = default!;
    public string? Strongs { get; set; }

    /// <summary>Omitted when the word is certain but its position in the verse is not.</summary>
    public int? LxxWordId { get; set; }

    /// <summary>Rahlfs reference, e.g. <c>Psa.9:22</c>; omitted when the unit is not certain.</summary>
    public string? Ref { get; set; }

    /// <summary>true or null (never false): <see cref="Ref"/> has another chapter or verse number than the Elberfelder verse.</summary>
    public bool? RefDiffers { get; set; }
}

public sealed class ReadingEditionsResponse
{
    /// <summary>All editions that have the word (main and non-main), in catalog order.</summary>
    public List<EditionRefResponse> Present { get; set; } = [];

    /// <summary>Main editions without the word, in catalog order.</summary>
    public List<EditionRefResponse> Missing { get; set; } = [];
}

public sealed class EditionRefResponse
{
    public string Code { get; set; } = default!;

    /// <summary>edition, translation, manuscript, version or unknown.</summary>
    public string Kind { get; set; } = default!;

    /// <summary>+n = n words later, -n = n words earlier; omitted for the same order.</summary>
    public int? Shift { get; set; }

    /// <summary>Original suffix when the shift is not a plain number (cross-verse, e.g. «14.24).</summary>
    public string? ShiftRaw { get; set; }
}

public sealed class NamedEntityResponse
{
    /// <summary>person or place.</summary>
    public string Kind { get; set; } = default!;
    public string Name { get; set; } = default!;
    /// <summary>English one-line STEP description.</summary>
    public string Brief { get; set; } = default!;
    /// <summary>Places only, and only with a certain match in the verse of the word (roadmap 0048).</summary>
    public PlaceLocationResponse? Location { get; set; }
}

public sealed class RenderingResponse
{
    public string Word { get; set; } = default!;
    public int Count { get; set; }
}

public sealed class MorphologyResponse
{
    public string Code { get; set; } = default!;
    public string? PartOfSpeech { get; set; }
    public string? Tense { get; set; }
    public string? Voice { get; set; }
    public string? Mood { get; set; }
    public string? Person { get; set; }
    public string? Case { get; set; }
    public string? Number { get; set; }
    public string? Gender { get; set; }
    public string? Degree { get; set; }
    public string? Stem { get; set; }
    public string? HebrewForm { get; set; }
    public string? State { get; set; }
    /// <summary>English STEP description, only when the decoder could not map the code.</summary>
    public string? Description { get; set; }
}

public sealed class MorphemeResponse
{
    /// <summary>prefix, root or suffix.</summary>
    public string Role { get; set; } = default!;
    public string Original { get; set; } = default!;
    public string? Strongs { get; set; }
    public string? Gloss { get; set; }
    public MorphologyResponse? Morphology { get; set; }
}

public sealed class LexiconSummaryResponse
{
    public string Strongs { get; set; } = default!;
    public string Lemma { get; set; } = default!;
    public string? Transliteration { get; set; }
    public string? Gloss { get; set; }
    public string? Definition { get; set; }
    /// <summary>The definition split into plain text and scripture reference segments (roadmap 0019); same text as <see cref="Definition"/>.</summary>
    public List<LexiconSegmentResponse>? DefinitionSegments { get; set; }
    public bool? DefinitionTruncated { get; set; }
}

public sealed class MappingProvenanceResponse
{
    /// <summary>ai or human.</summary>
    public string Source { get; set; } = default!;
    /// <summary>ISO 8601.</summary>
    public string CreatedAt { get; set; } = default!;
    public string? Model { get; set; }
    public string? ConfirmedAt { get; set; }
}

public sealed class CoMappedWordResponse
{
    public int WordId { get; set; }
    public string WordInContext { get; set; } = default!;
    public int PositionInVerse { get; set; }
    /// <summary>sameOriginal, addedWord or parent.</summary>
    public string Relation { get; set; } = default!;
}

/// <summary>Where a revision word comes from. Renderings and occurrence counts of its readings are Elb1871 statistics.</summary>
public sealed class RevisionWordInfoResponse
{
    public int Level { get; set; }

    /// <summary>same, changed or new.</summary>
    public string Change { get; set; } = default!;

    /// <summary>The Elb1871 word this one replaces (changed words only).</summary>
    public string? BaseWord { get; set; }
}
