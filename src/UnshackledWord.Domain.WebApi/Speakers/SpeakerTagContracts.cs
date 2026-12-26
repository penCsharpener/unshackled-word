namespace UnshackledWord.Domain.WebApi.Speakers;

/// <summary>One original word of a chapter, addressed as in <c>chapterOriginals</c> and the <c>original</c> ranges.</summary>
public sealed class SpeakerWordAddress
{
    public int Verse { get; set; }
    public int Position { get; set; }

    /// <summary>
    /// Only where two words share the position: 0 = the first, 1 = the second (order of <c>chapterOriginals</c>). Omitted: the whole position,
    /// that is the first word for <c>from</c> and the last one for <c>to</c>.
    /// </summary>
    public int? Occurrence { get; set; }
}

/// <summary>A range of original words within one Elberfelder chapter, both ends included.</summary>
public class SpeakerTagRangeRequest
{
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
    public SpeakerWordAddress? From { get; set; }
    public SpeakerWordAddress? To { get; set; }

    /// <summary><c>tagVersion</c> of the chapter answer the range was chosen in; omitted when that answer had none. A difference is a 409.</summary>
    public string? TagVersion { get; set; }

    /// <summary>Level of the chapter answer that is returned.</summary>
    public int Level { get; set; } = 200;
}

/// <summary><c>PUT api/speakers/tags</c>: exactly one of <see cref="SpeakerId"/> and <see cref="Narrator"/>.</summary>
public sealed class SaveSpeakerTagsRequest : SpeakerTagRangeRequest
{
    public int? SpeakerId { get; set; }

    /// <summary>Nobody speaks these words.</summary>
    public bool Narrator { get; set; }

    /// <summary>Query parameter: write nothing and answer with the chapter as it would be.</summary>
    public bool DryRun { get; set; }
}

/// <summary><c>DELETE api/speakers/tags</c>: restores the source for the range.</summary>
public sealed class ResetSpeakerTagsRequest : SpeakerTagRangeRequest;

/// <summary><c>GET api/speakers?q=&amp;limit=</c>.</summary>
public sealed class SearchSpeakersRequest
{
    /// <summary>Part of the German name, the English name or the key; empty = all, by colour rank.</summary>
    public string? Q { get; set; }

    public int Limit { get; set; } = 20;
}

public sealed class SearchSpeakersResponse
{
    public List<SpeakerResponse> Speakers { get; set; } = [];
}

/// <summary><c>POST api/speakers</c>: a new speaker; key and colour rank are assigned by the server.</summary>
public sealed class CreateSpeakerRequest
{
    public string NameDe { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
}
