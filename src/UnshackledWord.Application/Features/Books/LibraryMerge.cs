using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>The checks and the preview that the three merges share (roadmap 0047.9).</summary>
internal static class LibraryMerge
{
    /// <summary>Only maintainers merge, also not the creator; an entry cannot be merged into itself.</summary>
    public static LibraryOutcome<T>? Refusal<T>(LibraryCaller caller, int id, int intoId)
        where T : class
    {
        if (!caller.IsMaintainer) return LibraryOutcome<T>.Refused(LibraryStatus.Forbidden, LibraryErrorCodes.NotAllowed);

        return id == intoId ? LibraryOutcome<T>.Refused(LibraryStatus.Invalid, LibraryErrorCodes.SameEntry) : null;
    }

    public static async Task<LibraryOutcome<MergePreviewResponse>> PreviewAsync(ILibraryRepository repository, LibraryCaller caller,
        LibraryEntryKind kind, int id, int intoId, CancellationToken token)
    {
        if (Refusal<MergePreviewResponse>(caller, id, intoId) is { } refusal) return refusal;
        if (await repository.PreviewMergeAsync(kind, id, intoId, token) is not { } numbers)
        {
            return LibraryOutcome<MergePreviewResponse>.Refused(LibraryStatus.NotFound, LibraryErrorCodes.NotFound);
        }

        var code = numbers.Refusal == LibraryWriteStatus.Ok
            ? null
            : LibraryOutcome<MergePreviewResponse>.From(new LibraryWrite<object>(numbers.Refusal), LibraryErrorCodes.NotFound).Problem!.Code;

        return LibraryOutcome<MergePreviewResponse>.Ok(new MergePreviewResponse(numbers.Books, numbers.Readings, numbers.Isbns, numbers.Notes, code));
    }
}
