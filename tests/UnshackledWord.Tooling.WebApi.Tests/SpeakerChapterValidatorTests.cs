using UnshackledWord.Domain.WebApi.Speakers;
using Validator = UnshackledWord.Tooling.WebApi.Endpoints.Speakers.GetSpeakerChapter.GetSpeakerChapterRequestValidator;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0041.4: request checks of the speaker chapter endpoint; an unknown book passes (the endpoint answers 404).</summary>
public class SpeakerChapterValidatorTests
{
    [Theory]
    [InlineData(40, 22, 200, true)]
    [InlineData(29, 4, 0, true)]
    [InlineData(67, 1, 200, true)]
    [InlineData(40, 29, 200, false)]
    [InlineData(40, 0, 200, false)]
    [InlineData(40, 22, -1, false)]
    [InlineData(40, 22, 1001, false)]
    public void Validates(int book, int chapter, int level, bool valid) =>
        new Validator().Validate(new GetSpeakerChapterRequest { BibleBookId = book, Chapter = chapter, Level = level }).IsValid.ShouldBe(valid);
}
