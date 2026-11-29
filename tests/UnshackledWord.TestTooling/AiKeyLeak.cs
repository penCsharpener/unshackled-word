using System.Security.Cryptography;
using Shouldly;

namespace UnshackledWord.TestTooling;

/// <summary>
/// Roadmap 0032.10: the generated test key of the leak tests (long enough for the key rules, random per test, never a real key) and the
/// assertion that neither the key nor its last 8 characters appear in a text.
/// </summary>
public static class AiKeyLeak
{
    public static string NewSentinel() => $"uwtest-SENTINEL-4f2a9c{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12))}";

    /// <summary>Neither the key nor its last 8 characters, also URL-decoded, appear in any text. The last 4 may (shown to the owner on purpose).</summary>
    public static void ShouldNotContainKey(IEnumerable<string?> texts, string sentinel)
    {
        var tail = sentinel[^8..];
        foreach (var text in texts.OfType<string>().Where(t => t.Length > 0))
        {
            text.ShouldNotContain(sentinel, Case.Sensitive, $"the key leaked: {text}");
            text.ShouldNotContain(tail, Case.Sensitive, $"the last 8 characters of the key leaked: {text}");
            Uri.UnescapeDataString(text).ShouldNotContain(tail, Case.Sensitive, $"the key leaked URL-encoded: {text}");
        }
    }
}
