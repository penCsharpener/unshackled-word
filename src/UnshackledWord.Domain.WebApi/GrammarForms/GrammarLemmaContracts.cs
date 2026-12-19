namespace UnshackledWord.Domain.WebApi.GrammarForms;

/// <summary>Query of <c>GET api/grammar/lemmas</c> (roadmap 0037.2).</summary>
public sealed class SearchGrammarLemmasRequest
{
    /// <summary>Search text; tokens like <c>G3089</c>, <c>H6965B</c> or <c>G30</c> (prefix) filter on Strong's, every other token matches lemma, transliteration or gloss by prefix.</summary>
    public string? Q { get; set; }

    /// <summary>Optional <c>grc</c>, <c>hbo</c> or <c>arc</c>.</summary>
    public string? Language { get; set; }

    /// <summary>Hits to return, 1 to 50, default 20.</summary>
    public int Take { get; set; } = 20;
}

/// <summary>One suggestion of the lemma search: "λύω (G3089) · lösen".</summary>
public sealed class GrammarLemmaHitResponse
{
    public string LemmaKey { get; set; } = string.Empty;
    public string Language { get; set; } = string.Empty;
    public string Strongs { get; set; } = string.Empty;
    public string Lemma { get; set; } = string.Empty;
    public string Transliteration { get; set; } = string.Empty;

    /// <summary>German gloss when the vocab data has one, else the English gloss (see <see cref="GlossLanguage"/>).</summary>
    public string Gloss { get; set; } = string.Empty;

    /// <summary><c>de</c> or <c>en</c>.</summary>
    public string GlossLanguage { get; set; } = "en";

    public string PartOfSpeech { get; set; } = string.Empty;

    /// <summary>Occurrences over all corpora of the group (NT, OT, LXX confirmed and proposed).</summary>
    public int Count { get; set; }
}

/// <summary>Answer of <c>GET api/grammar/lemmas</c>.</summary>
public sealed class SearchGrammarLemmasResponse
{
    public List<GrammarLemmaHitResponse> Hits { get; set; } = [];
}

/// <summary>Route of <c>GET api/grammar/strongs/{strongs}/lemmas</c> (roadmap 0037.8f).</summary>
public sealed class GetGrammarLemmaKeysByStrongsRequest
{
    public string Strongs { get; set; } = string.Empty;
}

public sealed class GetGrammarLemmaKeysByStrongsResponse
{
    public List<string> LemmaKeys { get; set; } = [];
}

/// <summary>Route of <c>GET api/grammar/lemmas/{lemmaKey}</c>.</summary>
public sealed class GetGrammarLemmaRequest
{
    public string LemmaKey { get; set; } = string.Empty;
}

/// <summary>Header of a lemma group (<c>LemmaFormGroups</c>).</summary>
public sealed class GrammarLemmaGroupResponse
{
    public string LemmaKey { get; set; } = string.Empty;
    public string Language { get; set; } = string.Empty;
    public string BaseStrongs { get; set; } = string.Empty;
    public List<string> Variants { get; set; } = [];
    public string Lemma { get; set; } = string.Empty;
    public string Transliteration { get; set; } = string.Empty;
    public string Gloss { get; set; } = string.Empty;
    public string GlossLanguage { get; set; } = "en";
    public string PartOfSpeech { get; set; } = string.Empty;
    public int CountNt { get; set; }
    public int CountOt { get; set; }
    public int CountLxxConfirmed { get; set; }
    public int CountLxxProposed { get; set; }
}

/// <summary>Decoded morphology keys of a form row (<c>MorphologyKey</c> strings); keys that do not apply are omitted.</summary>
public sealed class GrammarFormKeysResponse
{
    public string? Tense { get; set; }
    public string? Voice { get; set; }
    public string? Mood { get; set; }
    public string? Person { get; set; }
    public string? Number { get; set; }
    public string? Gender { get; set; }
    public string? Case { get; set; }
    public string? Degree { get; set; }
    public string? Stem { get; set; }
    public string? HebrewForm { get; set; }
    public string? State { get; set; }
    public string? Suffix { get; set; }
}

/// <summary>One row of <c>LemmaForms</c>.</summary>
public sealed class GrammarFormRowResponse
{
    public string Code { get; set; } = string.Empty;
    public string Strongs { get; set; } = string.Empty;

    /// <summary>Paradigm family (<c>finite</c>, <c>participle</c>, <c>nominal</c>, ...).</summary>
    public string ParadigmGroup { get; set; } = string.Empty;

    public GrammarFormKeysResponse Keys { get; set; } = new();
    public string Form { get; set; } = string.Empty;
    public string FormKey { get; set; } = string.Empty;
    public List<string> Spellings { get; set; } = [];
    public int Occurrences { get; set; }

    /// <summary><c>nt</c>, <c>ot</c>, <c>lxx</c> or <c>added</c>.</summary>
    public string Corpus { get; set; } = string.Empty;

    /// <summary><c>confirmed</c> or <c>proposed</c>.</summary>
    public string Status { get; set; } = string.Empty;
}

/// <summary>The rows of one paradigm family (<c>finite</c>, <c>participle</c>, <c>nominal</c>, ...).</summary>
public sealed class GrammarParadigmGroupResponse
{
    public string ParadigmGroup { get; set; } = string.Empty;
    public List<GrammarFormRowResponse> Rows { get; set; } = [];
}

/// <summary>Answer of <c>GET api/grammar/lemmas/{lemmaKey}</c>: the group header and its raw rows grouped by paradigm family (the table layout comes in 0037.3).</summary>
public sealed class GetGrammarLemmaResponse
{
    public GrammarLemmaGroupResponse Group { get; set; } = new();
    public List<GrammarParadigmGroupResponse> ParadigmGroups { get; set; } = [];

    /// <summary>The ready layout (roadmap 0037.3): sections of tables with rows and cells; labels are language-neutral i18n keys.</summary>
    public List<GrammarSectionResponse> Sections { get; set; } = [];
}

/// <summary>One group of tables (<c>finite</c>, <c>imperative</c>, <c>participle</c>, ...); <see cref="TitleKey"/> is an i18n key.</summary>
public sealed class GrammarSectionResponse
{
    public string Id { get; set; } = string.Empty;
    public string TitleKey { get; set; } = string.Empty;
    public List<GrammarTableResponse> Tables { get; set; } = [];
}

/// <summary>One paradigm table; <see cref="Deponent"/> asks for the small "(dep.)" note.</summary>
public sealed class GrammarTableResponse
{
    public string Id { get; set; } = string.Empty;
    public List<string> TitleKeys { get; set; } = [];
    public bool Deponent { get; set; }
    public List<GrammarColumnResponse> Columns { get; set; } = [];
    public List<GrammarTableRowResponse> Rows { get; set; } = [];
}

public sealed class GrammarColumnResponse
{
    public string Key { get; set; } = string.Empty;
    public string LabelKey { get; set; } = string.Empty;
}

/// <summary>A row has one cell per column of its table, in column order; a cell without forms has an empty list.</summary>
public sealed class GrammarTableRowResponse
{
    public string RowKey { get; set; } = string.Empty;
    public List<string> LabelKeys { get; set; } = [];
    public List<GrammarCellResponse> Cells { get; set; } = [];
}

public sealed class GrammarCellResponse
{
    public string ColumnKey { get; set; } = string.Empty;
    public List<GrammarCellFormResponse> Forms { get; set; } = [];
}

public sealed class GrammarCellFormResponse
{
    public string Code { get; set; } = string.Empty;
    public string Form { get; set; } = string.Empty;

    /// <summary>Normalised form key; with <see cref="Code"/> the identity of the form (the occurrences query takes both).</summary>
    public string FormKey { get; set; } = string.Empty;

    public List<string> Spellings { get; set; } = [];
    public int Occurrences { get; set; }
    public string Corpus { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;

    /// <summary>Hebrew/Aramaic nominal state (absolute, construct, determined), shown as a marker on participles; null for Greek.</summary>
    public string? State { get; set; }

    /// <summary>Hebrew pronominal suffix (<c>3ms</c>); with <see cref="Code"/> and <see cref="FormKey"/> the identity of a suffixed form. Null otherwise.</summary>
    public string? Suffix { get; set; }

    /// <summary>Strong's variant of the form (<c>H6965I</c>); the Hebrew variant chips filter on it.</summary>
    public string? Strongs { get; set; }

    /// <summary>German gloss of the form ("er/sie/es löste"), shared by all forms of the cell with the same code and suffix (roadmap 0037.8); null when there is none.</summary>
    public string? Gloss { get; set; }

    /// <summary><c>confirmed</c> or <c>proposed</c> (proposals only for Admin/Maintainer, who see them with a "KI" marker); null without gloss.</summary>
    public string? GlossStatus { get; set; }
}

/// <summary>Answer of <c>GET api/grammar/lemmas/{lemmaKey}/rows</c>: every <c>LemmaForms</c> row of the group, flat, in paradigm order (the "Datenzeilen" block).</summary>
public sealed class GetGrammarLemmaRowsResponse
{
    public List<GrammarFormRowResponse> Rows { get; set; } = [];
}

/// <summary>Route and query of <c>GET api/grammar/lemmas/{lemmaKey}/occurrences</c> (roadmap 0037.4); the answer is a <c>GetStrongsOccurrencesResponse</c>.</summary>
public sealed class GetGrammarOccurrencesRequest
{
    public string LemmaKey { get; set; } = string.Empty;

    /// <summary>Morphology code of the form, e.g. <c>V-AAP-NSM</c>.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Normalised form (<c>FormKey</c> of the row), e.g. <c>λυσας</c> accented as stored.</summary>
    public string FormKey { get; set; } = string.Empty;

    /// <summary><c>nt</c> (default for Greek) or <c>ot</c> (default for Hebrew/Aramaic); <c>lxx</c> follows in roadmap 0037.6.</summary>
    public string? Corpus { get; set; }

    /// <summary><c>confirmed</c> (default) or <c>proposed</c>.</summary>
    public string? Status { get; set; }

    /// <summary>Hebrew pronominal suffix of the form (<c>3ms</c>); empty for forms without one.</summary>
    public string? Suffix { get; set; }

    /// <summary>1-based, 30 hits per page.</summary>
    public int Page { get; set; } = 1;
}
