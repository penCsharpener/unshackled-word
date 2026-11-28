using System.Text.RegularExpressions;

namespace UnshackledWord.Application.Features.AiKeys;

/// <summary>
/// Removes a key from text that may end up in <c>AgentRuns.StatusNote</c>, run reports or logs (a provider echoing the
/// key in an error body): the key itself, its URL-encoded form and any <c>Bearer</c>, <c>x-api-key</c> or
/// <c>x-goog-api-key</c> value become <c>***</c>.
/// </summary>
public static partial class SecretRedactor
{
    public const string Mask = "***";

    public static string Redact(string? text, AiSecret? secret = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text ?? string.Empty;
        }

        var result = text;
        if (secret is not null)
        {
            result = secret.Use(value =>
            {
                var redacted = result.Replace(value, Mask, StringComparison.Ordinal);
                var encoded = Uri.EscapeDataString(value);
                if (!string.Equals(encoded, value, StringComparison.Ordinal))
                {
                    redacted = redacted.Replace(encoded, Mask, StringComparison.OrdinalIgnoreCase);
                }

                return redacted;
            });
        }

        return HeaderValue().Replace(result, m => m.Groups["name"].Value + Mask);
    }

    [GeneratedRegex(@"(?<name>\bBearer\s+|\bx-(?:goog-)?api-key\s*[:=]\s*)\S+", RegexOptions.IgnoreCase)]
    private static partial Regex HeaderValue();
}
