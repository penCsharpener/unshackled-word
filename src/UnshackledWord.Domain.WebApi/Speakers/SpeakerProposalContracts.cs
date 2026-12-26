namespace UnshackledWord.Domain.WebApi.Speakers;

public static class SpeakerProposalStates
{
    public const string Pending = "pending";
    public const string Accepted = "accepted";
    public const string Rejected = "rejected";

    /// <summary>Replaced by a newer suggestion of the same user for the same range, or withdrawn.</summary>
    public const string Superseded = "superseded";
}

/// <summary>What a suggestion says about its range. Verses are Elberfelder verses of the chapter, as in <see cref="SpeakerWordAddress"/>.</summary>
public class SpeakerProposalResponse
{
    public int Id { get; set; }
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
    public SpeakerWordAddress From { get; set; } = new();
    public SpeakerWordAddress To { get; set; } = new();

    /// <summary>The wanted speaker; omitted for the narrator and for a reset.</summary>
    public int? SpeakerId { get; set; }

    public bool Narrator { get; set; }

    /// <summary>"Reset to the source" (suggested with <c>DELETE api/speakers/tags</c>).</summary>
    public bool Reset { get; set; }

    /// <summary><see cref="SpeakerProposalStates"/>.</summary>
    public string State { get; set; } = SpeakerProposalStates.Pending;

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>Why it was rejected.</summary>
    public string? Reason { get; set; }
}

/// <summary>202 of <c>PUT</c>/<c>DELETE api/speakers/tags</c> for a user without a maintainer role.</summary>
public sealed class SpeakerProposalCreatedResponse
{
    public SpeakerProposalResponse Proposal { get; set; } = new();
}

/// <summary><c>GET api/speakers/proposals/mine?bibleBookId=&amp;chapter=</c>; both or none.</summary>
public sealed class MySpeakerProposalsRequest
{
    public int? BibleBookId { get; set; }
    public int? Chapter { get; set; }
}

public sealed class MySpeakerProposalsResponse
{
    public List<SpeakerProposalResponse> Proposals { get; set; } = [];

    /// <summary>Every speaker a proposal names.</summary>
    public List<SpeakerResponse> Speakers { get; set; } = [];
}

/// <summary>What one original word shows. No object = narrator; <see cref="SpeakerId"/> omitted = quoted, speaker open.</summary>
public sealed class SpeakerWordValueResponse
{
    public int? SpeakerId { get; set; }
    public List<int>? Alternatives { get; set; }

    /// <summary>As <see cref="SpeakerRangeResponse.Origin"/>.</summary>
    public string Origin { get; set; } = string.Empty;
}

/// <summary>One word of a suggested range, with its speaker before and after, as at the time of the suggestion.</summary>
public sealed class SpeakerProposalWordResponse
{
    public int Verse { get; set; }
    public int Position { get; set; }
    public int Occurrence { get; set; }

    /// <summary>The original word; omitted when it is gone.</summary>
    public string? Text { get; set; }

    public SpeakerWordValueResponse? Before { get; set; }
    public SpeakerWordValueResponse? After { get; set; }
}

public sealed class SpeakerProposalReviewItemResponse : SpeakerProposalResponse
{
    public int AuthorUserId { get; set; }
    public string AuthorDisplayName { get; set; } = string.Empty;
    public string? DecidedByDisplayName { get; set; }

    /// <summary>Pending only: the range changed since the suggestion; accepting is a 409.</summary>
    public bool Stale { get; set; }

    public List<SpeakerProposalWordResponse> Words { get; set; } = [];
}

/// <summary><c>GET api/maintainer/speakers/proposals?page=&amp;pageSize=</c>.</summary>
public sealed class ListSpeakerProposalsRequest
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public sealed class SpeakerProposalReviewListResponse
{
    public List<SpeakerProposalReviewItemResponse> Proposals { get; set; } = [];
    public List<SpeakerResponse> Speakers { get; set; } = [];
    public int Total { get; set; }
    public int Pending { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

/// <summary><c>POST api/maintainer/speakers/proposals/{id}/accept</c>.</summary>
public sealed class AcceptSpeakerProposalRequest
{
    public int Id { get; set; }
}

/// <summary><c>GET api/maintainer/speakers/proposals/{id}/preview?level=</c>.</summary>
public sealed class SpeakerProposalRequest
{
    public int Id { get; set; }
    public int Level { get; set; } = 200;
}

/// <summary>The chapter as it is and as it would be after accepting.</summary>
public sealed class SpeakerProposalPreviewResponse
{
    public GetSpeakerChapterResponse Before { get; set; } = new();
    public GetSpeakerChapterResponse After { get; set; } = new();
}

/// <summary><c>POST api/maintainer/speakers/proposals/{id}/reject</c>.</summary>
public sealed class RejectSpeakerProposalRequest
{
    public int Id { get; set; }
    public string? Reason { get; set; }
}

/// <summary><c>GET api/maintainer/speakers/open?bibleBookId=&amp;page=&amp;pageSize=</c>.</summary>
public sealed class GetOpenSpeakersRequest
{
    public int? BibleBookId { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}

/// <summary>Consecutive verses of one chapter with words whose speaker the source leaves open and that have no confirmed own tag.</summary>
public sealed class OpenSpeakerPassageResponse
{
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
    public int FromVerse { get; set; }
    public int ToVerse { get; set; }

    /// <summary>Number of open original words.</summary>
    public int Words { get; set; }

    /// <summary>Speakers the source names for these words.</summary>
    public List<int> Candidates { get; set; } = [];
}

/// <summary>A confirmed own tag that is not applied.</summary>
public sealed class StaleSpeakerTagResponse
{
    public int BibleBookId { get; set; }

    /// <summary>Elberfelder chapter and verse.</summary>
    public int Chapter { get; set; }

    public int Verse { get; set; }
    public int Position { get; set; }
    public int Occurrence { get; set; }

    /// <summary><c>changed</c> (the word is another one now) or <c>gone</c>.</summary>
    public string Problem { get; set; } = string.Empty;

    /// <summary>Omitted for the narrator.</summary>
    public int? SpeakerId { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Counts of one book of the last import report.</summary>
public sealed class SpeakerImportBookResponse
{
    public int BibleBookId { get; set; }
    public int SourceWords { get; set; }
    public int Aligned { get; set; }
    public int WithSpeaker { get; set; }
    public int Filled { get; set; }
    public int Open { get; set; }
    public int SpansKept { get; set; }
    public int SpansCorrected { get; set; }
    public int SpansOpened { get; set; }
}

public sealed class OpenSpeakersResponse
{
    public List<OpenSpeakerPassageResponse> Passages { get; set; } = [];

    /// <summary>Passages over all pages.</summary>
    public int Total { get; set; }

    public int Page { get; set; }
    public int PageSize { get; set; }

    /// <summary>At most 200, in Bible order.</summary>
    public List<StaleSpeakerTagResponse> StaleTags { get; set; } = [];

    public int StaleTagCount { get; set; }

    /// <summary>Empty until the setup step <c>speaker-source</c> ran with this version.</summary>
    public List<SpeakerImportBookResponse> Report { get; set; } = [];

    /// <summary>Every speaker named above.</summary>
    public List<SpeakerResponse> Speakers { get; set; } = [];
}
