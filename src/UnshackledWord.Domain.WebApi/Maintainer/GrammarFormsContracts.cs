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
