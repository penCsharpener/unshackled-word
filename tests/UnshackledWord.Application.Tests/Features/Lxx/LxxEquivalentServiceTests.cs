using Microsoft.Extensions.Logging.Abstractions;
using UnshackledWord.Application.Features.Lxx;

namespace UnshackledWord.Application.Tests.Features.Lxx;

public class LxxEquivalentServiceTests
{
    private const int Gen11 = 1001001;

    private readonly ILxxEquivalentRepository _repository = Substitute.For<ILxxEquivalentRepository>();
    private readonly List<LxxEquivalentValue> _saved = [];

    public LxxEquivalentServiceTests()
    {
        _repository.HasInputAsync(Arg.Any<CancellationToken>()).Returns(true);
        _repository.GetTbesgNumbersAsync(Arg.Any<CancellationToken>()).Returns([new TbesgNumber(746, "ἀρχή", null), new TbesgNumber(1722, "ἐν", null)]);
        _repository.GetTokensAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        _repository.GetWordsAsync(1, Arg.Any<CancellationToken>())
            .Returns([new LxxEquivalentVerseWord(1, Gen11, "", "Gen.1:1", "ΕΝ"), new LxxEquivalentVerseWord(2, Gen11, "", "Gen.1:1", "ἀρχῇ,")]);
        _repository.SaveAsync(Arg.Do<IReadOnlyList<LxxEquivalentValue>>(_saved.AddRange), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IReadOnlyList<LxxEquivalentValue>>().Count);
    }

    [Fact]
    public async Task Writes_only_the_tokens_whose_values_change()
    {
        Tokens(Token("a", "ἐν", "1722", form: "ΕΝ", strongs: "G1722", wordId: 1), Token("b", "ἀρξῇ", "746"));

        (await RunAsync()).ShouldBe(1);

        _saved.ShouldBe([new LxxEquivalentValue("b", "ἀρχῇ", "G0746", 2)]);
    }

    [Fact]
    public async Task Clears_a_result_that_is_no_longer_certain()
    {
        Tokens(Token("a", "γῆν", "1093", form: "γῆν", strongs: "G1093", wordId: 9));

        await RunAsync();

        _saved.ShouldBe([new LxxEquivalentValue("a", null, null, null)]);
    }

    [Fact]
    public async Task Keeps_the_form_without_a_number_the_lexicon_does_not_know()
    {
        Tokens(Token("a", "ἀρξῇ", "9999"));

        await RunAsync();

        _saved.ShouldBe([new LxxEquivalentValue("a", "ἀρχῇ", null, 2)]);
    }

    [Fact]
    public async Task Writes_nothing_on_a_second_run()
    {
        Tokens(Token("b", "ἀρξῇ", "746", form: "ἀρχῇ", strongs: "G0746", wordId: 2));

        (await RunAsync()).ShouldBe(0);

        await _repository.DidNotReceive().SaveAsync(Arg.Any<IReadOnlyList<LxxEquivalentValue>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Does_nothing_while_an_import_is_missing()
    {
        _repository.HasInputAsync(Arg.Any<CancellationToken>()).Returns(false);

        (await RunAsync()).ShouldBe(0);

        await _repository.DidNotReceive().GetTokensAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    private Task<int> RunAsync()
        => new LxxEquivalentService(_repository, NullLogger<LxxEquivalentService>.Instance).MatchAllAsync(TestContext.Current.CancellationToken);

    private void Tokens(params LxxEquivalentToken[] tokens) => _repository.GetTokensAsync(1, Arg.Any<CancellationToken>()).Returns(tokens);

    private static LxxEquivalentToken Token(string id, string source, string sourceStrongs, string? form = null, string? strongs = null, int? wordId = null)
        => new(id, "noun", Gen11, source, sourceStrongs, form, strongs, wordId);
}
