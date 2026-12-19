namespace UnshackledWord.Domain.WebApi.Maintainer;

/// <summary>One run of the forms rebuild (<c>LemmaFormRebuilds</c>, roadmap 0037.1).</summary>
public sealed class GrammarFormsRunResponse
{
    public int Id { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary><c>running</c>, <c>succeeded</c> or <c>failed</c>.</summary>
    public string Status { get; set; } = string.Empty;

    public int? Groups { get; set; }
    public int? Rows { get; set; }

    /// <summary>Words without a paradigm group.</summary>
    public int? Skipped { get; set; }

    public string? Error { get; set; }
}

/// <summary>Row count of one corpus and status in <c>LemmaForms</c>.</summary>
public sealed class GrammarFormsCorpusCountResponse
{
    /// <summary><c>nt</c>, <c>ot</c>, <c>lxx</c> or <c>added</c>.</summary>
    public string Corpus { get; set; } = string.Empty;

    /// <summary><c>confirmed</c> or <c>proposed</c>.</summary>
    public string Status { get; set; } = string.Empty;

    public int Rows { get; set; }
}

/// <summary>Answer of <c>GET api/maintainer/grammar-forms/status</c>.</summary>
public sealed class GrammarFormsStatusResponse
{
    /// <summary>The last runs, newest first.</summary>
    public List<GrammarFormsRunResponse> Runs { get; set; } = [];

    public int Groups { get; set; }
    public List<GrammarFormsCorpusCountResponse> Corpora { get; set; } = [];

    /// <summary>A rebuild runs (this process or SeedDb).</summary>
    public bool Running { get; set; }

    /// <summary>An LXX tag changed after the newest successful run, or a per-lemma refresh failed after the last full rebuild: the LXX rows may be out of date, run a rebuild.</summary>
    public bool Stale { get; set; }

    /// <summary>The running or last job of this API process; null when none ran since the start.</summary>
    public SeedJobResponse? Job { get; set; }
}

/// <summary>202 answer of <c>POST api/maintainer/grammar-forms/rebuild</c>.</summary>
public sealed class StartGrammarFormsRebuildResponse
{
    /// <summary>Operation name of rebuild jobs in <see cref="SeedJobResponse.Operation"/>.</summary>
    public const string Operation = "grammarForms";

    public SeedJobResponse Job { get; set; } = new();
}

/// <summary>Body of <c>POST api/maintainer/grammar-forms/additions</c> and <c>PUT …/additions/{id}</c> (roadmap 0037.6b); <see cref="LemmaKey"/> is ignored on PUT.</summary>
public sealed class SaveGrammarFormAdditionRequest
{
    /// <summary>Route value of PUT and DELETE.</summary>
    public int Id { get; set; }

    public string LemmaKey { get; set; } = string.Empty;

    /// <summary>The Strong's variant (H6965I); may be empty for a group with one variant.</summary>
    public string? Strongs { get; set; }

    /// <summary>Robinson code (V-PAI-1P) or the root segment of the Hebrew code (Vqp1cp).</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Hebrew pronominal suffix (3ms); empty for Greek.</summary>
    public string? Suffix { get; set; }

    public string Form { get; set; } = string.Empty;

    /// <summary>Why the form was added ("Standardparadigma der Grammatiken").</summary>
    public string? Source { get; set; }

    /// <summary>Optional German gloss of the code ("er/sie/es löste"); POST only. Stored as confirmed human gloss (roadmap 0037.8), up to 200 characters.</summary>
    public string? Gloss { get; set; }
}

public sealed class DeleteGrammarFormAdditionRequest
{
    public int Id { get; set; }
}

/// <summary>One added form.</summary>
public sealed class GrammarFormAdditionResponse
{
    public int Id { get; set; }
    public string LemmaKey { get; set; } = string.Empty;
    public string Strongs { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string? Suffix { get; set; }
    public string Form { get; set; } = string.Empty;
    public string FormKey { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;

    /// <summary><c>proposed</c>, <c>confirmed</c> or <c>rejected</c> (roadmap 0037.10).</summary>
    public string Status { get; set; } = "confirmed";

    /// <summary><c>ai</c> (form-fill run) or <c>human</c> (roadmap 0037.10).</summary>
    public string Origin { get; set; } = "human";

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Query of <c>GET api/maintainer/grammar-forms/additions</c>.</summary>
public sealed class ListGrammarFormAdditionsRequest
{
    public string LemmaKey { get; set; } = string.Empty;
}

public sealed class ListGrammarFormAdditionsResponse
{
    public List<GrammarFormAdditionResponse> Additions { get; set; } = [];
}

/// <summary>Answer of the additions endpoints: the saved (or removed) addition and the group as <c>GET api/grammar/lemmas/{lemmaKey}</c> returns it, so the page re-renders.</summary>
public sealed class SaveGrammarFormAdditionResponse
{
    public GrammarFormAdditionResponse Addition { get; set; } = new();
    public GrammarForms.GetGrammarLemmaResponse? Lemma { get; set; }
}

/// <summary>Filter of the review list of added forms (<c>GET api/maintainer/grammar-forms/additions/review</c>, roadmap 0037.10).</summary>
public sealed class ListGrammarFormAdditionReviewRequest
{
    /// <summary>Part of the lemma key (Strong's number or lemma), empty = all groups.</summary>
    public string? Lemma { get; set; }

    /// <summary><c>proposed</c> (default), <c>confirmed</c>, <c>rejected</c> or <c>all</c>.</summary>
    public string? Status { get; set; }

    /// <summary>1-based page of 50 rows.</summary>
    public int? Page { get; set; }

    /// <summary>Table id of the paradigm layout (<c>finite.indicative.active</c>) or a prefix ending in <c>.*</c> (<c>participle.*</c>); empty = every table (roadmap 0037.11f).</summary>
    public string? TableFilter { get; set; }
}

/// <summary>An attested form of the same table as a proposed addition, for comparison in the review (roadmap 0037.11f).</summary>
public sealed class GrammarFormAdditionNeighbour
{
    public string Code { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Form { get; set; } = string.Empty;
}

/// <summary>One added form of the review list with the decoded German label of its code.</summary>
public sealed class GrammarFormAdditionReviewRow
{
    public GrammarFormAdditionResponse Addition { get; set; } = new();
    public string Lemma { get; set; } = string.Empty;

    /// <summary>Decoded German label of the code (empty when the group is gone or the code no longer decodes).</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>Occurrences of attested rows with the same code, suffix and form (0 = not attested); an attested proposal can only be rejected.</summary>
    public int Attested { get; set; }

    /// <summary>Id of the paradigm table the code belongs to (empty when the group has no layout cell for it).</summary>
    public string Table { get; set; } = string.Empty;

    /// <summary>Attested forms of the same table, best attested form per code (empty without table).</summary>
    public List<GrammarFormAdditionNeighbour> Neighbours { get; set; } = [];
}

/// <summary>One page of the review list of added forms.</summary>
public sealed class GrammarFormAdditionReviewListResponse
{
    public int Page { get; set; }
    public int PageSize { get; set; }

    /// <summary>Rows of the whole filter (all pages).</summary>
    public int Total { get; set; }

    /// <summary>Rows per status for the lemma filter (the status filter is not applied).</summary>
    public int Proposed { get; set; }
    public int Confirmed { get; set; }
    public int Rejected { get; set; }

    public List<GrammarFormAdditionReviewRow> Rows { get; set; } = [];
}

/// <summary>Review of one added form (<c>PUT api/maintainer/grammar-forms/additions/review</c>, roadmap 0037.10).</summary>
public sealed class ReviewGrammarFormAdditionRequest
{
    public int Id { get; set; }

    /// <summary><c>confirm</c>, <c>edit</c> (same rules as adding; saved confirmed as human; null fields keep the stored value) or <c>reject</c>.</summary>
    public string Action { get; set; } = string.Empty;

    public string? Strongs { get; set; }
    public string? Code { get; set; }
    public string? Suffix { get; set; }
    public string? Form { get; set; }

    /// <summary>Free-text reason; null keeps the stored one.</summary>
    public string? Source { get; set; }
}

/// <summary>Seed job names of the added forms (roadmap 0037.6b).</summary>
public static class GrammarFormAdditionsSeedJobs
{
    public const string ExportOperation = "grammarAdditionsSeedExport";
    public const string ImportOperation = "grammarAdditionsSeedImport";
}

/// <summary>Seed job names of the confirmed form glosses (roadmap 0037.8).</summary>
public static class GrammarFormGlossesSeedJobs
{
    public const string ExportOperation = "grammarGlossesSeedExport";
    public const string ImportOperation = "grammarGlossesSeedImport";
}
