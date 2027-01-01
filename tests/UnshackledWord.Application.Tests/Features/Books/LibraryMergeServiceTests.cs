using UnshackledWord.Application.Features.Books;

namespace UnshackledWord.Application.Tests.Features.Books;

/// <summary>Roadmap 0047.9: who may merge, and what the refusals and the preview answer.</summary>
public class LibraryMergeServiceTests
{
    private static readonly LibraryCaller Creator = new(7, false);
    private static readonly LibraryCaller Maintainer = new(9, true);

    private readonly ILibraryRepository _repository = Substitute.For<ILibraryRepository>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private BookService Books() => new(_repository, Substitute.For<IReadingRepository>(), TimeProvider.System);

    [Fact]
    public async Task Only_maintainers_merge_and_preview_also_not_the_creator()
    {
        var statuses = new[]
        {
            (await Books().MergeAsync(Creator, 1, 2, Ct)).Status,
            (await new AuthorService(_repository).MergeAsync(Creator, 1, 2, Ct)).Status,
            (await new PublisherService(_repository).MergeAsync(Creator, 1, 2, Ct)).Status,
            (await Books().PreviewMergeAsync(Creator, 1, 2, Ct)).Status,
            (await new AuthorService(_repository).PreviewMergeAsync(Creator, 1, 2, Ct)).Status,
            (await new PublisherService(_repository).PreviewMergeAsync(Creator, 1, 2, Ct)).Status,
        };

        statuses.ShouldAllBe(s => s == LibraryStatus.Forbidden);
        _repository.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Equal_ids_are_invalid()
    {
        var merge = await Books().MergeAsync(Maintainer, 3, 3, Ct);
        var preview = await new AuthorService(_repository).PreviewMergeAsync(Maintainer, 3, 3, Ct);

        (merge.Status, merge.Problem!.Code).ShouldBe((LibraryStatus.Invalid, LibraryErrorCodes.SameEntry));
        (preview.Status, preview.Problem!.Code).ShouldBe((LibraryStatus.Invalid, LibraryErrorCodes.SameEntry));
        _repository.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(LibraryWriteStatus.NotFound, LibraryStatus.NotFound, LibraryErrorCodes.NotFound)]
    [InlineData(LibraryWriteStatus.PagesDiffer, LibraryStatus.Conflict, LibraryErrorCodes.PagesDiffer)]
    [InlineData(LibraryWriteStatus.BothReading, LibraryStatus.Conflict, LibraryErrorCodes.BothReading)]
    public async Task A_refused_merge_has_its_code(LibraryWriteStatus refusal, LibraryStatus status, string code)
    {
        _repository.MergeBooksAsync(1, 2, Maintainer, Arg.Any<CancellationToken>()).Returns(new LibraryWrite<LibraryBook>(refusal));

        var outcome = await Books().MergeAsync(Maintainer, 1, 2, Ct);

        (outcome.Status, outcome.Problem!.Code).ShouldBe((status, code));
    }

    [Fact]
    public async Task The_preview_of_a_refused_merge_is_ok_and_carries_the_code()
    {
        _repository.PreviewMergeAsync(LibraryEntryKind.Book, 1, 2, Arg.Any<CancellationToken>())
            .Returns(new LibraryMergeNumbers(null, 2, 1, LibraryWriteStatus.PagesDiffer, 3));

        var outcome = await Books().PreviewMergeAsync(Maintainer, 1, 2, Ct);

        outcome.Status.ShouldBe(LibraryStatus.Ok);
        outcome.Response.ShouldBe(new(null, 2, 1, 3, LibraryErrorCodes.PagesDiffer));
        (await Books().PreviewMergeAsync(Maintainer, 1, 99, Ct)).Status.ShouldBe(LibraryStatus.NotFound);
    }
}
