using UnshackledWord.Domain.Models.PrintLayouts;

namespace UnshackledWord.Domain.Tests.Model.PrintLayouts;

public class IsbnTests
{
    [Theory]
    [InlineData("9783161484100", "9783161484100")]
    [InlineData("978-3-16-148410-0", "9783161484100")]
    [InlineData(" 978 3 16 148410 0 ", "9783161484100")]
    [InlineData("978\u20133\u201316\u2013148410\u20130", "9783161484100")]
    [InlineData("979-10-90636-07-1", "9791090636071")]
    [InlineData("0-306-40615-2", "9780306406157")]
    [InlineData("0306406152", "9780306406157")]
    [InlineData("0-8044-2957-X", "9780804429573")]
    [InlineData("0-8044-2957-x", "9780804429573")]
    public void TryNormalize_ShouldReturn13Digits(string input, string expected)
    {
        Isbn.TryNormalize(input, out var isbn13).ShouldBe(IsbnError.None);
        isbn13.ShouldBe(expected);
    }

    [Theory]
    [InlineData("9783161484101")]
    [InlineData("978-3-16-148401-0")]
    [InlineData("0-306-40615-3")]
    [InlineData("0-8044-2957-9")]
    public void TryNormalize_WithWrongCheckDigit_ShouldSaySo(string input)
    {
        Isbn.TryNormalize(input, out var isbn13).ShouldBe(IsbnError.CheckDigit);
        isbn13.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("123456789")]
    [InlineData("12345678901")]
    [InlineData("X306406152")]
    [InlineData("978316148410X")]
    [InlineData("4006381333931")] // a valid EAN-13 that is no ISBN
    [InlineData("978.3.16.148410.0")]
    [InlineData("９７８３１６１４８４１００")]
    public void TryNormalize_WithSomethingElse_ShouldSayFormat(string? input)
    {
        Isbn.TryNormalize(input, out _).ShouldBe(IsbnError.Format);
    }
}
