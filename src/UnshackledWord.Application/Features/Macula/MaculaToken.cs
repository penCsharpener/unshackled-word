namespace UnshackledWord.Application.Features.Macula;

/// <summary>The two MACULA corpora (roadmap 0033).</summary>
public static class MaculaLanguages
{
    public const string Greek = "greek";
    public const string Hebrew = "hebrew";
}

/// <summary>
/// Which TSV columns the import reads, per language (roadmap 0043.3). Raise a number when a new column is stored: installations with an unchanged commit
/// then get it without a full reload. Hebrew 2 = with <c>greek</c> and <c>greekstrong</c>.
/// </summary>
public static class MaculaColumns
{
    public const int Greek = 1;
    public const int Hebrew = 2;

    public static int VersionOf(string language) => language switch
    {
        MaculaLanguages.Greek => Greek,
        MaculaLanguages.Hebrew => Hebrew,
        _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unknown MACULA language."),
    };
}

/// <summary>What <c>MaculaImports</c> says about the last import of a language.</summary>
public sealed record MaculaImportState(string Commit, int ColumnsVersion);

/// <summary>
/// One row of a MACULA TSV: a Greek word or a Hebrew morpheme (roadmap 0033.3). <see cref="Id"/> is the <c>xml:id</c>; the referent ids are normalized to
/// <c>xml:id</c> (the Hebrew <c>participantref</c> drops the <c>o</c> prefix in the source). <see cref="HeadId"/>, <see cref="Relation"/> and
/// <see cref="HeadElided"/> are derived from the syntax trees (roadmap 0033.4, <c>MaculaHeadResolver</c>); the STEP word follows from the alignment, which
/// writes the column directly. <see cref="Greek"/>, <see cref="GreekStrongs"/> (Hebrew only: MACULA's Septuagint equivalent, columns <c>greek</c> and
/// <c>greekstrong</c> as delivered, imported since roadmap 0043.3) and <see cref="Gloss"/> (not imported) are empty when the TSV lacks the column.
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
    IReadOnlyList<string> SubjectRefIds,
    string? HeadId = null,
    string Relation = MaculaRelations.Rel,
    bool HeadElided = false,
    string Greek = "",
    string GreekStrongs = "",
    string Gloss = "");

/// <summary>The derived label codes of <c>Relation</c> (roadmap 0033, 03-import-and-model.md).</summary>
public static class MaculaRelations
{
    public const string Subject = "s";
    public const string Object = "o";
    public const string IndirectObject = "io";
    public const string SecondObject = "o2";
    public const string Predicate = "p";
    public const string Adverbial = "adv";
    public const string Verb = "v";
    public const string VerbComplement = "vc";
    public const string Determiner = "det";
    public const string Attribute = "attr";
    public const string Apposition = "appos";
    public const string Genitive = "gen";
    public const string Preposition = "prep";
    public const string Conjunction = "conj";

    /// <summary>Anything else; also the label of a sentence root.</summary>
    public const string Rel = "rel";
}

/// <summary>One row for the alignment of a language: a MACULA token, grouped to words by (chapter, verse, word number).</summary>
public sealed record MaculaAlignToken(string Id, int Chapter, int Verse, int WordNo, string Text);

/// <summary>One STEP word of a book for the alignment; chapter and verse are in the counting of the language (Hebrew: AltChapter/AltVerse where STEP has them).</summary>
public sealed record StepAlignWord(int Id, int Chapter, int Verse, string Text);
