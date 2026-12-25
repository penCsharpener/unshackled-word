namespace UnshackledWord.Domain.Models.PrintLayouts;

/// <summary>Values of <c>PrintLayouts.State</c>.</summary>
public static class PrintLayoutStates
{
    public const string Proposed = "proposed";
    public const string Active = "active";
    public const string Rejected = "rejected";
}

/// <summary>Values of <c>PrintLayoutProposals.State</c> (roadmap 0040.12).</summary>
public static class PrintProposalStates
{
    public const string Pending = "pending";
    public const string Accepted = "accepted";
    public const string Rejected = "rejected";

    /// <summary>Replaced by a newer suggestion of the same user for the same page, or withdrawn (the user sent the current state).</summary>
    public const string Superseded = "superseded";
}

/// <summary>Values of <c>PrintLayouts.BookStart</c>: where a Bible book starts.</summary>
public static class PrintLayoutBookStarts
{
    public const string Continuous = "continuous";

    /// <summary>The next page, left or right.</summary>
    public const string NewPage = "newPage";

    public const string NewLeftPage = "newLeftPage";
    public const string NewRightPage = "newRightPage";

    public static readonly IReadOnlyList<string> All = [Continuous, NewPage, NewLeftPage, NewRightPage];
}

/// <summary>Limits of a printed edition; the check constraints of migration 0076 say the same.</summary>
public static class PrintLayoutRules
{
    public const int MaxNameLength = 120;
    public const int MaxPage = 10_000;
    public const int MinLinesPerColumn = 30;
    public const int MaxLinesPerColumn = 70;
    public const decimal MinColumnWidthEm = 16m;
    public const decimal MaxColumnWidthEm = 44m;
    public const int MaxIsbns = 50;
    public const int MaxEmptyLines = 6;

    /// <summary>Pending page suggestions one user may have, over all editions.</summary>
    public const int MaxPendingProposals = 200;

    /// <summary>Editions in state <c>proposed</c> one user may have.</summary>
    public const int MaxProposedLayouts = 10;

    public const int MaxReasonLength = 500;
}
