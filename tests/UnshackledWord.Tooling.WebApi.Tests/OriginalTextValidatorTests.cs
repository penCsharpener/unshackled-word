using Shouldly;
using UnshackledWord.Domain.WebApi.Elberfelder.GetOriginalText;
using UnshackledWord.Tooling.WebApi.Endpoints.OriginalText;
using Xunit;

namespace UnshackledWord.Tooling.WebApi.Tests;

public sealed class OriginalTextValidatorTests
{
    [Theory]
    [InlineData(1, null, null, true)]
    [InlineData(66, "original", null, true)]
    [InlineData(39, "lxx", "og", true)]
    [InlineData(27, "lxx", "th", true)]
    [InlineData(40, "lxx", null, false)]
    [InlineData(0, null, null, false)]
    [InlineData(67, null, null, false)]
    [InlineData(1, "german", null, false)]
    [InlineData(27, "lxx", "both", false)]
    public void Validate_ShouldAcceptOnlyKnownBooksTextsAndForms(int book, string? text, string? form, bool valid) =>
        new GetOriginalTextValidator().Validate(new GetOriginalTextRequest { BibleBookId = book, Text = text, Form = form }).IsValid.ShouldBe(valid);
}
