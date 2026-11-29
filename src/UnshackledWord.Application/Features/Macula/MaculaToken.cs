namespace UnshackledWord.Application.Features.Macula;

/// <summary>The two MACULA corpora (roadmap 0033).</summary>
public static class MaculaLanguages
{
    public const string Greek = "greek";
    public const string Hebrew = "hebrew";
}

/// <summary>
/// One row of a MACULA TSV: a Greek word or a Hebrew morpheme (roadmap 0033.3). <see cref="Id"/> is the <c>xml:id</c>; the referent ids are normalized to
/// <c>xml:id</c> (the Hebrew <c>participantref</c> drops the <c>o</c> prefix in the source). Head, label and STEP word are filled later (0033.4).
/// </summary>
public sealed record MaculaToken(
    string Id,
    int BibleBookId,
    int Chapter,
    int Verse,
    int WordNo,
    int? MorphemeNo,
    string Text,
    string Class,
    IReadOnlyList<string> ReferentIds,
    IReadOnlyList<string> SubjectRefIds);
