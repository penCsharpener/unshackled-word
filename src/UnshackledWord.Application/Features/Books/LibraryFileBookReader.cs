using System.Text.Json;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>
/// Reads one book of a file and checks it with the validators of the normal endpoints. Used for the file of the library and for the file of a user's
/// own data.
/// </summary>
public sealed class LibraryFileBookReader
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly SaveAuthorRequestValidator AuthorValidator = new();
    private static readonly SavePublisherRequestValidator PublisherValidator = new();

    private readonly SaveBookRequestValidator _validator;

    public LibraryFileBookReader(TimeProvider time)
    {
        _validator = new SaveBookRequestValidator(time);
    }

    /// <summary>The book, or else what is wrong with it. <paramref name="title"/> names it in both cases, cut to the longest title.</summary>
    public bool TryRead(JsonElement element, int position, out FileBook? book, out string? title, out string field)
    {
        book = null;
        title = TitleOf(element);
        field = LibraryErrorCodes.Format;

        LibraryFileBook? read;
        try
        {
            read = element.ValueKind == JsonValueKind.Object ? element.Deserialize<LibraryFileBook>(Json) : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return false;
        }

        if (read is null) return false;

        var authors = read.Authors ?? [];
        // the count first: the file may name any number of authors
        if (authors.Count is 0 or > LibraryRules.MaxAuthors)
        {
            field = LibraryErrorCodes.Authors;
            return false;
        }

        // equal names get the same id, so that the validator of the book sees the duplicate
        var ids = new List<int>(authors.Count);
        var names = new Dictionary<(string, string, string), int>();
        var cleaned = new List<AuthorData>(authors.Count);
        foreach (var author in authors)
        {
            var request = new SaveAuthorRequest { LastName = author?.LastName, FirstName = author?.FirstName, Note = author?.Note };
            var result = AuthorValidator.Validate(request);
            if (!result.IsValid)
            {
                field = result.Errors[0].ErrorCode;
                return false;
            }

            var data = new AuthorData(LibraryText.Clean(request.LastName)!, LibraryText.Clean(request.FirstName), LibraryText.Clean(request.Note));
            var name = (data.LastName.ToLowerInvariant(), data.FirstName?.ToLowerInvariant() ?? "", data.Note?.ToLowerInvariant() ?? "");
            if (!names.TryGetValue(name, out var id)) names.Add(name, id = names.Count + 1);

            ids.Add(id);
            cleaned.Add(data);
        }

        PublisherData? publisher = null;
        if (read.Publisher is { } given)
        {
            var result = PublisherValidator.Validate(new SavePublisherRequest { Name = given.Name, Place = given.Place });
            if (!result.IsValid)
            {
                field = result.Errors[0].ErrorCode;
                return false;
            }

            publisher = new PublisherData(LibraryText.Clean(given.Name)!, LibraryText.Clean(given.Place));
        }

        var save = new SaveBookRequest
        {
            Title = read.Title,
            Subtitle = read.Subtitle,
            AuthorIds = ids,
            FirstPage = read.FirstPage,
            LastPage = read.LastPage,
            Year = read.Year,
            Edition = read.Edition,
            Description = read.Description,
            Isbns = read.Isbns?.Select(i => i ?? string.Empty).ToList(),
        };
        var checks = _validator.Validate(save);
        if (!checks.IsValid)
        {
            field = checks.Errors[0].ErrorCode;
            return false;
        }

        if (!LibraryIsbns.TryRead(save.Isbns, out var isbns, out var code))
        {
            field = code;
            return false;
        }

        book = new FileBook(position, LibraryText.Clean(read.Title)!, LibraryText.Clean(read.Subtitle), cleaned, publisher, read.FirstPage,
            read.LastPage, read.Year, LibraryText.Clean(read.Edition), LibraryText.Clean(read.Description), isbns);
        field = string.Empty;

        return true;
    }

    private static string? TitleOf(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;

        foreach (var property in element.EnumerateObject())
        {
            if (!property.Name.Equals("title", StringComparison.OrdinalIgnoreCase) || property.Value.ValueKind != JsonValueKind.String) continue;

            string? value;
            try
            {
                value = LibraryText.Clean(property.Value.GetString());
            }
            catch (InvalidOperationException)
            {
                // half of a surrogate pair
                return null;
            }

            if (value is null || value.Length <= LibraryRules.MaxTitleLength) return value;

            var length = char.IsHighSurrogate(value[LibraryRules.MaxTitleLength - 1]) ? LibraryRules.MaxTitleLength - 1 : LibraryRules.MaxTitleLength;

            return value[..length];
        }

        return null;
    }
}
