using System.Text.Json;

namespace UnshackledWord.Application.Features.Books;

/// <summary>Opens an uploaded file of the library or of a user's own data and checks its head, <c>format</c> and <c>formatVersion</c>.</summary>
internal static class LibraryFileHead
{
    /// <summary>The document, which the caller disposes, or null with the code the file is refused with.</summary>
    public static JsonDocument? Open(ReadOnlyMemory<byte> content, string formatName, int currentVersion, out string code)
    {
        // the byte order mark some editors add
        if (content.Span.StartsWith("\uFEFF"u8)) content = content[3..];

        code = LibraryErrorCodes.FileFormat;

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(content);
        }
        catch (JsonException)
        {
            return null;
        }

        var root = document.RootElement;
        if (!NamesAreText(root))
        {
            document.Dispose();
            return null;
        }

        if (root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("format", out var format)
            && format.ValueKind == JsonValueKind.String
            && IsText(format, formatName))
        {
            if (root.TryGetProperty("formatVersion", out var version)
                && version.ValueKind == JsonValueKind.Number
                && version.TryGetInt32(out var number)
                && number == currentVersion)
            {
                code = string.Empty;
                return document;
            }

            code = LibraryErrorCodes.FileVersion;
        }

        document.Dispose();

        return null;
    }

    /// <summary>
    /// A property name with half of a surrogate pair makes every later search for a property throw, so such a file is refused. The depth is
    /// bounded by the parser.
    /// </summary>
    private static bool NamesAreText(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    try
                    {
                        _ = property.Name;
                    }
                    catch (InvalidOperationException)
                    {
                        return false;
                    }

                    if (!NamesAreText(property.Value)) return false;
                }

                return true;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    if (!NamesAreText(item)) return false;
                }

                return true;
            default:
                return true;
        }
    }

    private static bool IsText(JsonElement value, string text)
    {
        try
        {
            return value.GetString() == text;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
