using UnshackledWord.Application.Features.PrintLayouts;

namespace UnshackledWord.Application.Tests.Features.PrintLayouts;

/// <summary>Roadmap 0040.9: visibility and caching of the column starts.</summary>
public class PrintLayoutColumnsServiceTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Reader : IPrintBibleTextReader
    {
        public List<PrintTextWord> Words { get; set; } = Enumerable.Range(1, 20).Select(i => new PrintTextWord(1_001_001, i, "abc")).ToList();
        public int Reads { get; private set; }

        public Task<IEnumerable<PrintTextWord>> ReadAsync(CancellationToken token = default)
        {
            Reads++;
            return Task.FromResult<IEnumerable<PrintTextWord>>(Words.ToList());
        }
    }

    private readonly IPrintLayoutRepository _repository = Substitute.For<IPrintLayoutRepository>();
    private readonly Reader _reader = new();
    private readonly Clock _clock = new();
    private readonly PrintLayoutColumnsCache _cache;
    private readonly PrintLayoutColumnsService _service;

    public PrintLayoutColumnsServiceTests()
    {
        _cache = new PrintLayoutColumnsCache(_clock);
        _service = new PrintLayoutColumnsService(_repository, _reader, _cache);
        _repository.GetColumnsAsync(default, default).ReturnsForAnyArgs([]);
        _repository.GetBreaksAsync(default, default).ReturnsForAnyArgs([]);
        _repository.GetPagesAsync(default, default).ReturnsForAnyArgs([]);
        Stored("active", _clock.Now);
    }

    private void Stored(string state, DateTimeOffset updatedAt, int lastPage = 2) =>
        _repository.GetAsync(1, Arg.Any<CancellationToken>()).Returns(new PrintLayout(1,
            new PrintLayoutData("A", 1, lastPage, 1, 40, 20m, false, "continuous", true, false, [], state), 7, 0, updatedAt));

    private Task<PrintLayoutColumnsOutcome> GetAsync(PrintLayoutCaller? caller = null) =>
        _service.GetAsync(1, caller ?? new PrintLayoutCaller(null, false), TestContext.Current.CancellationToken);

    private Task ColumnsWereRead(int times) => _repository.Received(times).GetColumnsAsync(1, Arg.Any<CancellationToken>());

    [Fact]
    public async Task SecondRequest_ShouldReadNeitherTextNorColumns()
    {
        var first = await GetAsync();
        var second = await GetAsync();

        second.Answer.ShouldBeSameAs(first.Answer);
        first.IsPublic.ShouldBeTrue();
        _reader.Reads.ShouldBe(1);
        await ColumnsWereRead(1);
    }

    [Fact]
    public async Task ChangedEdition_OrInvalidate_ShouldRecompute()
    {
        var first = await GetAsync();

        Stored("active", _clock.Now.AddSeconds(1), lastPage: 4);
        var changed = await GetAsync();
        _cache.Invalidate(1);
        await GetAsync();

        changed.Answer!.Response.Columns.Count.ShouldBe(4);
        changed.Answer.Hash.ShouldNotBe(first.Answer!.Hash);
        _reader.Reads.ShouldBe(1);
        await ColumnsWereRead(3);
    }

    [Fact]
    public async Task Text_ShouldBeReadAgain_AfterItsLifetimeOrASetupStep_AndAnswersKeptIfUnchanged()
    {
        var first = await GetAsync();

        _clock.Now += PrintLayoutColumnsCache.TextLifetime;
        (await GetAsync()).Answer.ShouldBeSameAs(first.Answer);
        _reader.Reads.ShouldBe(2);

        _reader.Words = _reader.Words.Take(10).ToList();
        await _cache.SeedDataChangedAsync("elb1871-text", TestContext.Current.CancellationToken);
        var changed = await GetAsync();

        _reader.Reads.ShouldBe(3);
        changed.Answer!.Response.Columns[1].Position.ShouldBe(6);
        await ColumnsWereRead(2);
    }

    [Fact]
    public async Task Answer_ShouldCarryParagraphsAndShortPages()
    {
        _repository.GetBreaksAsync(default, default).ReturnsForAnyArgs(
            [new RecordedBreak(1_001_001, 4, 0, "abc"), new RecordedBreak(1_001_001, 9, 2, "abc")]);
        _repository.GetPagesAsync(default, default).ReturnsForAnyArgs(
            [new RecordedPage(1, null, default), new RecordedPage(2, 38, default), new RecordedPage(9, 12, default)]);

        var response = (await GetAsync()).Answer!.Response;

        response.Breaks!.Select(b => (b.Position, b.EmptyLinesBefore)).ShouldBe([(4, null), (9, 2)]);
        response.LineCounts!.Select(l => (l.Page, l.LineCount)).ShouldBe([(2, 38)]);
    }

    [Fact]
    public async Task EmptyText_ShouldNotBeKept()
    {
        var words = _reader.Words;
        _reader.Words = [];
        (await GetAsync()).Answer!.Response.Columns.ShouldBeEmpty();

        _reader.Words = words;

        (await GetAsync()).Answer!.Response.Columns.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ProposedEdition_ShouldBeForAuthorAndMaintainerOnly_EvenWhenCached()
    {
        Stored("proposed", _clock.Now);

        var author = await GetAsync(new PrintLayoutCaller(7, false));

        author.Answer.ShouldNotBeNull();
        author.IsPublic.ShouldBeFalse();
        (await GetAsync(new PrintLayoutCaller(8, true))).Answer.ShouldNotBeNull();
        (await GetAsync(new PrintLayoutCaller(8, false))).Answer.ShouldBeNull();
        (await GetAsync()).Answer.ShouldBeNull();
        (await _service.GetAsync(99, new PrintLayoutCaller(8, true), TestContext.Current.CancellationToken)).Answer.ShouldBeNull();
    }
}
