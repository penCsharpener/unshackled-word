namespace UnshackledWord.Application.Features.Books;

/// <summary>The signed-in user who asks; <see cref="IsMaintainer"/> is true for Admin and Maintainer.</summary>
public sealed record LibraryCaller(int UserId, bool IsMaintainer);

/// <summary>
/// Who may do what with an entry of the shared library (books, authors, publishers; roadmap 0047) and the limits of its fields. Every signed-in user sees
/// and adds entries.
/// </summary>
public static class LibraryRules
{
    public const int PageSize = 50;
    public const int MaxNameHits = 20;

    public const int MaxTitleLength = 200;
    public const int MaxEditionLength = 40;
    public const int MaxDescriptionLength = 1000;
    public const int MaxPage = 10_000;
    public const int MinYear = 1400;
    public const int MaxAuthors = 20;
    public const int MaxIsbns = 10;

    public const int MaxPersonNameLength = 100;
    public const int MaxNoteLength = 60;
    public const int MaxPublisherNameLength = 120;
    public const int MaxPlaceLength = 80;

    /// <summary>Change and delete: the creator and maintainers.</summary>
    public static bool CanEdit(LibraryCaller caller, int createdByUserId) => caller.IsMaintainer || caller.UserId == createdByUserId;

    /// <summary>A maintainer's change to somebody else's entry goes to the admin log; changing one's own does not.</summary>
    public static bool IsLogged(LibraryCaller caller, int createdByUserId) => caller.IsMaintainer && caller.UserId != createdByUserId;
}
