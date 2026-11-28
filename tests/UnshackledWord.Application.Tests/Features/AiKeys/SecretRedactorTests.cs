using UnshackledWord.Application.Features.AiKeys;

namespace UnshackledWord.Application.Tests.Features.AiKeys;

public class SecretRedactorTests
{
    private const string Key = "uwtest-abc/def+ghi=1234";

    [Fact]
    public void Redact_RemovesTheKeyAndItsUrlEncodedForm()
    {
        var text = $"invalid key {Key} (sent as {Uri.EscapeDataString(Key)})";

        var redacted = SecretRedactor.Redact(text, AiSecret.From(Key));

        redacted.ShouldNotContain(Key);
        redacted.ShouldNotContain(Uri.EscapeDataString(Key));
        redacted.ShouldNotContain("1234");
        redacted.ShouldContain("invalid key ***");
    }

    [Theory]
    [InlineData("Authorization: Bearer sk-live-something", "Authorization: Bearer ***")]
    [InlineData("x-api-key: sk-ant-xyz rest", "x-api-key: *** rest")]
    [InlineData("X-Goog-Api-Key: AIzaXYZ", "X-Goog-Api-Key: ***")]
    public void Redact_RemovesHeaderValuesWithoutTheSecret(string text, string expected)
    {
        SecretRedactor.Redact(text).ShouldBe(expected);
    }

    [Fact]
    public void Redact_KeepsOrdinaryText()
    {
        SecretRedactor.Redact("HTTP 401: unauthorized", AiSecret.From(Key)).ShouldBe("HTTP 401: unauthorized");
        SecretRedactor.Redact(null).ShouldBe(string.Empty);
    }
}
