namespace UnshackledWord.Domain.WebApi.Maintainer;

/// <summary>Confirmed and proposed check rows of one source in one language (<c>text-parse</c>, <c>vocab</c>, <c>ai</c>, <c>human</c>).</summary>
public sealed class CompositionCoverageSource
{
    public string Source { get; set; } = string.Empty;

    /// <summary>Keys with a confirmed check row of this source.</summary>
    public int Confirmed { get; set; }

    /// <summary>Keys with a proposed check row of this source (waiting for review).</summary>
    public int Proposed { get; set; }
}

/// <summary>
/// The state of every lexicon entry of one language. The six state counts are disjoint and add up to <see cref="Lexicon"/>:
/// <c>links + primitive + foreign + unknown + proposed + unchecked</c>.
/// </summary>
public sealed class CompositionCoverageLanguage
{
    /// <summary><c>greek</c>, <c>hebrew</c> or <c>aramaic</c> (Aramaic uses H keys, the lexicon tells them apart).</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>Entries of this language in <c>StepStrongsLexicon</c>.</summary>
    public int Lexicon { get; set; }

    /// <summary>Confirmed check with parts (<c>links</c>), whatever the source.</summary>
    public int Links { get; set; }

    /// <summary>Confirmed check <c>primitive</c> ("ohne Daten" counts <c>primitive</c>, <c>foreign</c> and <c>unknown</c> together in the UI).</summary>
    public int Primitive { get; set; }

    public int Foreign { get; set; }

    public int Unknown { get; set; }

    /// <summary>No confirmed check, but an open proposal: waiting for review. The public page still shows these as unchecked.</summary>
    public int Proposed { get; set; }

    /// <summary>Neither a confirmed check nor a proposal.</summary>
    public int Unchecked { get; set; }

    /// <summary>All entries with an open proposal, also those that already hold a confirmed check (a proposed replacement); not part of the sum.</summary>
    public int OpenProposals { get; set; }

    /// <summary>Confirmed and proposed check rows per source.</summary>
    public List<CompositionCoverageSource> Sources { get; set; } = [];
}

/// <summary>Response of <c>GET api/maintainer/composition/status</c>.</summary>
public sealed class CompositionCoverageResponse
{
    /// <summary>Greek, Hebrew, Aramaic, in this order.</summary>
    public List<CompositionCoverageLanguage> Languages { get; set; } = [];

    /// <summary>Check keys that are not in the lexicon (after a STEP re-import); listed in data quality, not counted above.</summary>
    public int CheckKeysOutsideLexicon { get; set; }
}

/// <summary>Body of <c>POST api/maintainer/composition/parse</c> (roadmap 0034.14).</summary>
public sealed class CompositionParseRequest
{
    /// <summary>True = preview: the job builds the text parse and reports the diff to the stored rows, and writes nothing.</summary>
    public bool DryRun { get; set; }
}

/// <summary>The running or last text re-parse job (<c>GET api/maintainer/composition/parse</c>).</summary>
public sealed class CompositionParseStatusResponse
{
    /// <summary>Operation name of the job in <see cref="SeedJobResponse.Operation"/>.</summary>
    public const string Operation = "compositionParse";

    /// <summary>Null when the last job was another operation or none ran since the API started.</summary>
    public SeedJobResponse? Job { get; set; }
}

/// <summary>Operation names of the composition seed jobs (<c>GET api/maintainer/seed/status</c> shows them).</summary>
public static class CompositionSeedJobs
{
    public const string ExportOperation = "compositionSeedExport";
    public const string ImportOperation = "compositionSeedImport";
}
