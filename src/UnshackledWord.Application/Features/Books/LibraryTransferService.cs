using System.Text;
using System.Text.Json;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>A file to download.</summary>
public sealed record FileDownload(byte[] Content, string FileName);

/// <summary>Moves the library between installations (roadmap 0047.15 and 0047.16). The endpoints allow admins only.</summary>
public sealed class LibraryTransferService
{
    /// <summary>Below the request limit of the server (30,000,000 bytes). The export refuses what the import would not take.</summary>
    public const int MaxFileBytes = 25 * 1024 * 1024;

    public const int MaxBooks = 20_000;

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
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

    /// <summary><c>library-YYYYMMDD-HHmmss.json</c>, or the code of the import limit the library is beyond.</summary>
    public async Task<LibraryOutcome<FileDownload>> ExportAsync(string appVersion, CancellationToken token = default)
    {
        var books = await _repository.ExportBooksAsync(token);
        if (books.Count > MaxBooks) return LibraryOutcome<FileDownload>.Refused(LibraryStatus.Conflict, LibraryErrorCodes.TooManyBooks);

        var now = _time.GetUtcNow().UtcDateTime;
        var file = new LibraryFile(LibraryFile.FormatName, LibraryFile.CurrentVersion, now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond)),
            appVersion, books);

        var content = new UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(file, Json) + "\n");
        if (content.Length > MaxFileBytes) return LibraryOutcome<FileDownload>.Refused(LibraryStatus.Conflict, LibraryErrorCodes.FileTooLarge);

        return LibraryOutcome<FileDownload>.Ok(
            new FileDownload(content, $"library-{now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture)}.json"));
    }

    /// <summary>The file is untrusted. The caller checks <see cref="MaxFileBytes"/> before reading it into memory.</summary>
    public async Task<LibraryOutcome<LibraryImportResponse>> ImportAsync(int adminUserId, ReadOnlyMemory<byte> content, bool preview,
        CancellationToken token = default)
    {
        if (content.Length > MaxFileBytes) return Refused(LibraryErrorCodes.FileTooLarge);

        using var document = LibraryFileHead.Open(content, LibraryFile.FormatName, LibraryFile.CurrentVersion, out var code);
        if (document is null) return Refused(code);

        var root = document.RootElement;
        if (!root.TryGetProperty("books", out var list) || list.ValueKind != JsonValueKind.Array) return Refused(LibraryErrorCodes.FileFormat);
        if (list.GetArrayLength() > MaxBooks) return Refused(LibraryErrorCodes.TooManyBooks);

        List<FileBook> books = [];
        List<LibraryImportDropped> dropped = [];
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
