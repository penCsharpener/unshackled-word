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
