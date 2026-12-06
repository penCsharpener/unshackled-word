namespace UnshackledWord.Domain.WebApi.Maintainer;

/// <summary>Body of <c>POST api/maintainer/composition/vocab-sync</c> (roadmap 0034.10f).</summary>
public sealed class CompositionVocabSyncRequest
{
    /// <summary>True = preview: the job computes the numbers and the lists and writes nothing.</summary>
    public bool DryRun { get; set; }
}

/// <summary>The running or last vocab to composition job (<c>GET api/maintainer/composition/vocab-sync</c>).</summary>
public sealed class CompositionVocabSyncStatusResponse
{
    /// <summary>Operation name of the job in <see cref="SeedJobResponse.Operation"/>.</summary>
    public const string Operation = "compositionVocabSync";

    /// <summary>Null when the last job was another operation or none ran since the API started.</summary>
    public SeedJobResponse? Job { get; set; }
}

/// <summary>Body of <c>POST api/maintainer/composition/to-vocab</c> (roadmap 0034.11f).</summary>
public sealed class CompositionVocabWriteBackRequest
{
    /// <summary>True = preview: the job computes the per-key list and writes nothing.</summary>
    public bool DryRun { get; set; }
}

/// <summary>The running or last composition to vocab roots job (<c>GET api/maintainer/composition/to-vocab</c>).</summary>
public sealed class CompositionVocabWriteBackStatusResponse
{
    /// <summary>Operation name of the job in <see cref="SeedJobResponse.Operation"/>.</summary>
    public const string Operation = "compositionVocabWriteBack";

    /// <summary>Null when the last job was another operation or none ran since the API started.</summary>
    public SeedJobResponse? Job { get; set; }
}
