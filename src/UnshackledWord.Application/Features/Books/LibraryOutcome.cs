using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

public enum LibraryStatus
{
    Ok,
    Invalid,
    Forbidden,
    NotFound,
    Conflict,
}

/// <summary>Result of a service call: <see cref="Response"/> when <see cref="Status"/> is Ok (null after a delete), else <see cref="Problem"/>.</summary>
public sealed record LibraryOutcome<T>(LibraryStatus Status, T? Response = null, LibraryProblem? Problem = null)
    where T : class
{
    public static LibraryOutcome<T> Ok(T? response) => new(LibraryStatus.Ok, response);

    public static LibraryOutcome<T> Refused(LibraryStatus status, string code) => new(status, null, new LibraryProblem { Code = code });

    /// <summary>The answer to a write the repository refused.</summary>
    public static LibraryOutcome<T> From<TEntry>(LibraryWrite<TEntry> write, string existsCode) => write.Status switch
    {
        LibraryWriteStatus.NotFound => Refused(LibraryStatus.NotFound, LibraryErrorCodes.NotFound),
        LibraryWriteStatus.Forbidden => Refused(LibraryStatus.Forbidden, LibraryErrorCodes.NotAllowed),
        LibraryWriteStatus.UnknownAuthor => Refused(LibraryStatus.Invalid, LibraryErrorCodes.UnknownAuthor),
        LibraryWriteStatus.UnknownPublisher => Refused(LibraryStatus.Invalid, LibraryErrorCodes.UnknownPublisher),
        LibraryWriteStatus.SameEntry => Refused(LibraryStatus.Invalid, LibraryErrorCodes.SameEntry),
        LibraryWriteStatus.PagesDiffer => Refused(LibraryStatus.Conflict, LibraryErrorCodes.PagesDiffer),
        LibraryWriteStatus.BothReading => Refused(LibraryStatus.Conflict, LibraryErrorCodes.BothReading),
        LibraryWriteStatus.InUse => Refused(LibraryStatus.Conflict, LibraryErrorCodes.InUse),
        LibraryWriteStatus.NameExists => new(LibraryStatus.Conflict, null, new LibraryProblem { Code = existsCode, ExistingId = write.ExistingId }),
        LibraryWriteStatus.IsbnInUse => new(LibraryStatus.Conflict, null, new LibraryProblem
        {
            Code = LibraryErrorCodes.IsbnInUse,
            Isbn = write.Conflict!.Isbn13,
            Book = new LibraryBookReference(write.Conflict.BookId, write.Conflict.Title),
        }),
        _ => throw new InvalidOperationException($"No refusal: {write.Status}."),
    };
}
