using Shouldly;
using UnshackledWord.Application.Features.Lxx;
using UnshackledWord.Application.Features.OriginalText;
using UnshackledWord.Domain.Models.Study;
using Xunit;

namespace UnshackledWord.Application.Tests.Features.OriginalText;

public sealed class OriginalTextServiceTests
{
    [Fact]
    public void BuildOriginal_ShouldKeepEveryVerseAndTheOrderOfTheWords()
    {
        var verses = OriginalTextService.BuildOriginal([19003001, 19003002], [Word(7, 19003002, "b"), Word(5, 19003002, "a")], [], new HashSet<int>());

        verses.Select(v => v.HebRefId).ShouldBe([19003001, 19003002]);
        verses[0].Words.ShouldBeEmpty();
        verses[0].Ids.ShouldBeEmpty();
        verses[0].Links.ShouldBeEmpty();
        verses[1].Words.ShouldBe(["b", "a"]);
        verses[1].Ids.ShouldBe([7, 5]);
        verses[1].Partial.ShouldBeNull();
        verses[1].Additions.ShouldBeNull();
    }

    [Fact]
    public void BuildOriginal_ShouldGiveLinksAsGermanPositionAndWordIndex_DroppingWordsOfOtherVerses()
    {
        var verses = OriginalTextService.BuildOriginal(
            [40001001, 40001002],
            [Word(10, 40001001, "a"), Word(11, 40001001, "b"), Word(20, 40001002, "c")],
            [Link(40001001, 1, 11), Link(40001001, 2, 10), Link(40001001, 3, 20), Link(40001002, 4, 20)],
            new HashSet<int> { 11, 20 });

        verses[0].Links!.Select(l => $"{l[0]}:{l[1]}").ShouldBe(["1:1", "2:0"]);
        verses[1].Links!.Select(l => $"{l[0]}:{l[1]}").ShouldBe(["4:0"]);
        verses[0].Partial.ShouldBe([1]);
        verses[1].Partial.ShouldBe([0]);
    }

    [Theory]
    [InlineData("th", "theodotion")]
    [InlineData("og", "oldgreek")]
    public void BuildLxx_ShouldKeepOnlyTheChosenTextFormOfDaniel(string form, string expected)
    {
        var rows = Rows(
            [27001001],
            [Unit(1, 27001001, 1, "th"), Unit(2, 27001001, 2, "og")],
            [LxxWord(1, 1, 1, "theodotion"), LxxWord(2, 2, 1, "oldgreek")]);

        var verse = OriginalTextService.BuildLxx(rows, form).Single();

        verse.Words.ShouldBe([expected]);
        verse.Links.ShouldBeNull();
    }

    [Fact]
    public void BuildLxx_ShouldSeparateAdditionsAndMarkThoseBeforeTheVerse()
    {
        var rows = Rows(
            [17001001, 17001002],
            [
                Unit(1, 17001001, 1, mapKind: "addition", subverse: 1),
                Unit(2, 17001001, 2),
                Unit(3, 17001001, 3, mapKind: "addition", subverse: 2),
            ],
            [LxxWord(12, 1, 2, "b"), LxxWord(11, 1, 1, "a"), LxxWord(21, 2, 1, "text"), LxxWord(31, 3, 1, "after")]);

        var verses = OriginalTextService.BuildLxx(rows, "th");

        verses[0].Words.ShouldBe(["text"]);
        verses[0].Additions!.Count.ShouldBe(2);
        verses[0].Additions![0].Words.ShouldBe(["a", "b"]);
        verses[0].Additions![0].Ids.ShouldBe([11, 12]);
        verses[0].Additions![0].Label.ShouldBe("Est.1:1.1");
        verses[0].Additions![0].Before.ShouldBe(true);
        verses[0].Additions![1].Before.ShouldBeNull();
        verses[1].Words.ShouldBeEmpty();
        verses[1].Additions.ShouldBeNull();
    }

    private static ChapterOriginalWordRow Word(int id, int hebRefId, string text) => new() { Id = id, HebRefId = hebRefId, Original = text };

    private static BookMappingRow Link(int hebRefId, int position, int wordId) => new() { HebRefId = hebRefId, GermanPosition = position, StepWordId = wordId };

    private static LxxChapterRows Rows(List<int> verses, List<LxxUnitRow> units, List<LxxWordRow> words) => new() { ElbHebRefIds = verses, Units = units, Words = words };

    private static LxxUnitRow Unit(int id, int hebRefId, int sort, string textForm = "", string mapKind = "one", int subverse = 0) => new()
    {
        Id = id,
        BibleBookId = hebRefId / 1_000_000,
        Chapter = 1,
        Verse = 1,
        Subverse = subverse,
        SortOrder = sort,
        TextForm = textForm,
        MapKind = mapKind,
        HebRefId = mapKind == "addition" ? null : hebRefId,
        AfterHebRefId = mapKind == "addition" ? hebRefId : null,
    };

    private static LxxWordRow LxxWord(int id, int unitId, int position, string text) => new() { Id = id, LxxVerseId = unitId, Position = position, Greek = text };
}
