using System.Text;
using System.Text.Json;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>Moves the library between installations (roadmap 0047.15 and 0047.16). The endpoints allow admins only.</summary>
public sealed class LibraryTransferService
{
    public const int MaxFileBytes = 10 * 1024 * 1024;
    public const int MaxBooks = 5_000;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly ILibraryTransferRepository _repository;
    private readonly TimeProvider _time;
    private readonly LibraryFileBookReader _reader;

    public LibraryTransferService(ILibraryTransferRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
        _reader = new LibraryFileBookReader(time);
    }

    /// <summary><c>library-YYYYMMDD-HHmmss.json</c>.</summary>
    public async Task<(byte[] Content, string FileName)> ExportAsync(string appVersion, CancellationToken token = default)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var file = new LibraryFile(LibraryFile.FormatName, LibraryFile.CurrentVersion, now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond)),
            appVersion, await _repository.ExportBooksAsync(token));

        var content = new UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(file, Json) + "\n");

        return (content, $"library-{now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture)}.json");
    }

    /// <summary>The file is untrusted. The caller checks <see cref="MaxFileBytes"/> before reading it into memory.</summary>
    public async Task<LibraryOutcome<LibraryImportResponse>> ImportAsync(int adminUserId, ReadOnlyMemory<byte> content, bool preview,
        CancellationToken token = default)
    {
        if (content.Length > MaxFileBytes) return Refused(LibraryErrorCodes.FileTooLarge);

        // the byte order mark some editors add
        if (content.Span.StartsWith("\uFEFF"u8)) content = content[3..];

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(content);
        }
        catch (JsonException)
        {
            return Refused(LibraryErrorCodes.FileFormat);
        }

        List<FileBook> books = [];
        List<LibraryImportDropped> dropped = [];
        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("format", out var format)
                || format.ValueKind != JsonValueKind.String
                || !format.ValueEquals(LibraryFile.FormatName))
            {
                return Refused(LibraryErrorCodes.FileFormat);
            }

            if (!root.TryGetProperty("formatVersion", out var version)
                || version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt32(out var number)
                || number != LibraryFile.CurrentVersion)
            {
                return Refused(LibraryErrorCodes.FileVersion);
            }

            if (!root.TryGetProperty("books", out var list) || list.ValueKind != JsonValueKind.Array) return Refused(LibraryErrorCodes.FileFormat);
            if (list.GetArrayLength() > MaxBooks) return Refused(LibraryErrorCodes.TooManyBooks);

            var position = 0;
            foreach (var element in list.EnumerateArray())
            {
                if (_reader.TryRead(element, ++position, out var book, out var title, out var field))
                {
                    books.Add(book!);
                }
                else
                {
                    dropped.Add(new LibraryImportDropped(position, title, "invalid", field));
                }
            }
        }

        var result = await _repository.ImportAsync(adminUserId, books, dropped.Count, preview, token);

        dropped.AddRange(result.Books.Where(b => b.Match.Kind != LibraryMatchKind.New)
            .Select(b => new LibraryImportDropped(b.Book.Position, b.Book.Title, Reason(b.Match.Kind), BookId: b.Match.BookId)));

        return LibraryOutcome<LibraryImportResponse>.Ok(new LibraryImportResponse(preview, result.AddedBooks, result.AddedAuthors,
            result.AddedPublishers, result.Books.Where(b => b.Match.Kind == LibraryMatchKind.New).Select(b => b.Book.Title).ToList(),
            dropped.OrderBy(d => d.Position).ToList()));
    }

    private static string Reason(LibraryMatchKind kind) => kind switch
    {
        LibraryMatchKind.IsbnExists => "isbnExists",
        LibraryMatchKind.SameBook => "sameBook",
        LibraryMatchKind.TwiceInFile => "twiceInFile",
        _ => throw new InvalidOperationException($"Not dropped: {kind}."),
    };

    private static LibraryOutcome<LibraryImportResponse> Refused(string code) =>
        LibraryOutcome<LibraryImportResponse>.Refused(LibraryStatus.Invalid, code);
}
