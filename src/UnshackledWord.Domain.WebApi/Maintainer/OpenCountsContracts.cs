namespace UnshackledWord.Domain.WebApi.Maintainer;

/// <summary>Open items per review queue (roadmap 0046.3).</summary>
public sealed class OpenCountsResponse
{
    /// <summary>Open agent verse proposals of all runs, LXX ones included ("KI-Vorschläge").</summary>
    public int Agent { get; set; }

    /// <summary>Open units of "LXX prüfen": proposed tags and open AI proposals.</summary>
    public int Lxx { get; set; }

    /// <summary>Public notes waiting for approval.</summary>
    public int Notes { get; set; }

    /// <summary>Pending speaker suggestions of users plus open AI speaker suggestions.</summary>
    public int Speakers { get; set; }

    public int Tsk { get; set; }

    public int PrintLayouts { get; set; }
}
