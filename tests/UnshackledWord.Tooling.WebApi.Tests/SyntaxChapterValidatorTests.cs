using UnshackledWord.Domain.WebApi.Syntax;
using Validator = UnshackledWord.Tooling.WebApi.Endpoints.Syntax.GetSyntaxChapter.GetSyntaxChapterRequestValidator;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0033.5: request checks of the syntax chapter endpoint; an unknown book passes (the endpoint answers 404).</summary>
public class SyntaxChapterValidatorTests
{
    [Theory]
    [InlineData(66, 1, true)]
    [InlineData(43, 21, true)]
    [InlineData(1, 50, true)]
    [InlineData(19, 119, true)]
    [InlineData(0, 1, true)]
    [InlineData(67, 1, true)]
    [InlineData(66, 23, false)]
    [InlineData(43, 0, false)]
    public void Validates(int book, int chapter, bool valid) =>
        new Validator().Validate(new GetSyntaxChapterRequest { BibleBookId = book, Chapter = chapter }).IsValid.ShouldBe(valid);
}
