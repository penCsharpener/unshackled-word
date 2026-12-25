namespace UnshackledWord.Domain.Models.PrintLayouts;

/// <summary>Values of <c>PrintLayouts.State</c>.</summary>
public static class PrintLayoutStates
{
    public const string Proposed = "proposed";
    public const string Active = "active";
    public const string Rejected = "rejected";
}

/// <summary>Values of <c>PrintLayouts.BookStart</c>: where a Bible book starts.</summary>
public static class PrintLayoutBookStarts
{
    public const string Continuous = "continuous";
    public const string NewPage = "newPage";
    public const string NewLeftPage = "newLeftPage";

    public static readonly IReadOnlyList<string> All = [Continuous, NewPage, NewLeftPage];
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
}
