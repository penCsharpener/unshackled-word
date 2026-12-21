using UnshackledWord.Application.Features.Reading;
using UnshackledWord.Domain.WebApi.Reading;

namespace UnshackledWord.Application.Tests.Features.Reading;

public class ReadingValidatorsTests
{
    [Theory]
    [InlineData(null, null, null, false)]
    [InlineData(null, false, null, false)]
    [InlineData(null, true, true, false)]
    [InlineData("  ", null, null, false)]
    [InlineData("2027", null, null, true)]
    [InlineData(null, true, null, true)]
    [InlineData(null, null, true, true)]
    [InlineData(null, null, false, true)]
    public void UpdatePass_ShouldRefuseAnEmptyChange_Deactivating_AndContradictions(string? name, bool? active, bool? finished, bool valid) =>
        new UpdateReadingPassRequestValidator().Validate(new UpdateReadingPassRequest { Id = 7, Name = name, Active = active, Finished = finished }).IsValid.ShouldBe(valid);

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(80, true)]
    [InlineData(81, false)]
    public void CreatePass_ShouldLimitTheTrimmedNameToTheColumn(int length, bool valid) =>
        new CreateReadingPassRequestValidator().Validate(new CreateReadingPassRequest { Name = $" {new string('a', length)} " }).IsValid.ShouldBe(valid);

    [Theory]
    [InlineData(new[] { 1, 176 }, true, null, true)]
    [InlineData(new[] { 1 }, null, null, false)]
    [InlineData(new[] { 1 }, true, "fr", false)]
    [InlineData(new int[0], true, null, false)]
    [InlineData(new[] { 0 }, true, null, false)]
    [InlineData(new[] { 201 }, true, null, false)]
    [InlineData(new[] { 3, 3 }, true, null, false)]
    public void Mark_ShouldOnlyAcceptDistinctVersesOfAChapter(int[] verses, bool? read, string? language, bool valid) =>
        new MarkChapterReadingRequestValidator()
            .Validate(new MarkChapterReadingRequest { BookId = 43, Chapter = 3, Verses = verses, Read = read, Language = language }).IsValid.ShouldBe(valid);
}
