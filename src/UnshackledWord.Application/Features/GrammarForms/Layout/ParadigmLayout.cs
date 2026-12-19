namespace UnshackledWord.Application.Features.GrammarForms.Layout;

/// <summary>One group of tables of a lemma (roadmap 0037.3), e.g. all finite verb tables. <see cref="TitleKey"/> is a language-neutral i18n key.</summary>
public sealed record ParadigmSection(string Id, string TitleKey, IReadOnlyList<ParadigmTable> Tables);

/// <summary>One table; <see cref="Deponent"/> is set when a form of it has a Robinson deponent voice (D, O, E, N) so the frontend adds a small "(dep.)" note; the keys (<c>mood.indicative</c>, <c>voice.active</c>, <c>tense.present</c>, <c>person.first</c>, <c>number.singular</c>) are translated by the frontend.</summary>
public sealed record ParadigmTable(
    string Id,
    IReadOnlyList<string> TitleKeys,
    IReadOnlyList<ParadigmColumn> Columns,
    IReadOnlyList<ParadigmRow> Rows,
    bool Deponent = false);

public sealed record ParadigmColumn(string Key, string LabelKey);

/// <summary>A row always has one cell per column of its table; a cell without forms is empty.</summary>
public sealed record ParadigmRow(string RowKey, IReadOnlyList<string> LabelKeys, IReadOnlyList<ParadigmCell> Cells);

public sealed record ParadigmCell(string ColumnKey, IReadOnlyList<ParadigmCellForm> Forms);

public sealed record ParadigmCellForm(string Code, string Form, string FormKey, IReadOnlyList<string> Spellings, int Occurrences, string Corpus, string Status, string? State = null, string? Suffix = null, string? Strongs = null);
