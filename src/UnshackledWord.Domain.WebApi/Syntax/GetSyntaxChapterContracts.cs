namespace UnshackledWord.Domain.WebApi.Syntax;

/// <summary><c>GET api/syntax/chapter/{bibleBookId}/{chapter}</c> (roadmap 0033.5): Elberfelder counting, books 1..66; 404 for any other book.</summary>
public sealed class GetSyntaxChapterRequest
{
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
}

/// <summary>
/// The MACULA syntax of one Elberfelder chapter, keyed by the STEP words of the "original" panel. Only STEP words that line up with a MACULA word
/// appear in <c>words</c>; a STEP word that is absent (TR/Byz-only variants, about 4 % of the Greek words) has no syntax data and the panel shows it muted.
/// A verse without any such word is absent too, and an empty MACULA table gives an empty <c>verses</c> list.
/// </summary>
public sealed class GetSyntaxChapterResponse
{
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }

    /// <summary>The MACULA data that applies: "greek" (Nestle 1904, New Testament) or "hebrew" (WLC, Old Testament).</summary>
    public string Language { get; set; } = string.Empty;

    public List<SyntaxVerseResponse> Verses { get; set; } = [];
}

/// <summary>One Elberfelder verse; the STEP words are the ones of <c>api/elberfelder/chapterOriginals</c> for the same verse.</summary>
public sealed class SyntaxVerseResponse
{
    public int HebRefId { get; set; }
    public int Verse { get; set; }
    public List<SyntaxWordResponse> Words { get; set; } = [];
}

/// <summary>The syntax of one STEP word (a Hebrew word is the sum of its MACULA morphemes, see <c>SyntaxChapterMapper</c>).</summary>
public sealed class SyntaxWordResponse
{
    /// <summary>The STEP word id (as <c>originalId</c> in the original panel).</summary>
    public int StepWordId { get; set; }

    /// <summary>MACULA label code: s, o, io, o2, p, adv, v, vc, det, attr, appos, gen, prep, conj, rel (the client translates it).</summary>
    public string Relation { get; set; } = string.Empty;

    /// <summary>Head word; omitted for the root of a sentence.</summary>
    public SyntaxTargetResponse? Head { get; set; }

    /// <summary>True (else omitted) when the head is the parent of an elided verb, the panel shows "(Verb ergänzt)".</summary>
    public bool? HeadElided { get; set; }

    /// <summary>Words this word refers to (MACULA referent / participant reference); omitted when none.</summary>
    public List<SyntaxTargetResponse>? Referents { get; set; }

    /// <summary>Words that are the implied subject of this verb (MACULA subject reference); omitted when none.</summary>
    public List<SyntaxTargetResponse>? SubjectRefs { get; set; }
}

/// <summary>
/// A head, referent or subject. <c>stepWordId</c> is set when the target lines up with a STEP word; the reference is then in Elberfelder counting
/// (the verse of that STEP word) and <c>form</c> is the STEP text. An unaligned target has no <c>stepWordId</c>; its reference is MACULA's counting
/// (Hebrew versification) and <c>form</c> the MACULA text. The client compares the verse with the verse of the word to tell a chip from an arc.
/// </summary>
public sealed class SyntaxTargetResponse
{
    public int? StepWordId { get; set; }
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
    public int Verse { get; set; }
    public string Form { get; set; } = string.Empty;
}
