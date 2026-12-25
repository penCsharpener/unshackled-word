using System.Security.Cryptography;
using System.Text.Json;

namespace UnshackledWord.Application.Features.PrintLayouts;

/// <summary><see cref="Answer"/> is null if the edition does not exist or the caller may not see it.</summary>
public sealed record PrintLayoutColumnsOutcome(PrintLayoutColumnsAnswer? Answer, bool IsPublic = false);

/// <summary>The column starts of an edition (roadmap 0040.9), visible as the edition itself.</summary>
public sealed class PrintLayoutColumnsService
{
    private readonly IPrintLayoutRepository _repository;
    private readonly IPrintBibleTextReader _reader;
    private readonly PrintLayoutColumnsCache _cache;

    public PrintLayoutColumnsService(IPrintLayoutRepository repository, IPrintBibleTextReader reader, PrintLayoutColumnsCache cache)
    {
        _repository = repository;
        _reader = reader;
        _cache = cache;
    }

    public async Task<PrintLayoutColumnsOutcome> GetAsync(int id, PrintLayoutCaller caller, CancellationToken token = default)
    {
        var generation = _cache.Generation(id);
        var layout = await _repository.GetAsync(id, token);
        if (layout is null || !caller.CanSee(layout)) return new PrintLayoutColumnsOutcome(null);

        var isPublic = layout.Data.State == Domain.Models.PrintLayouts.PrintLayoutStates.Active;
        var text = await _cache.GetTextAsync(_reader, token);
        if (_cache.Find(id, layout.UpdatedAt, text) is { } cached) return new PrintLayoutColumnsOutcome(cached, isPublic);

        var recorded = await _repository.GetColumnsAsync(id, token);
        var data = layout.Data;
        var edition = new PrintColumnEstimator.Edition(data.FirstPage, data.LastPage, data.ColumnsPerPage, data.BookStart, data.EvenPagesLeft);
        var result = PrintColumnEstimator.Estimate(text, edition, recorded);
        var response = new Domain.WebApi.PrintLayouts.PrintLayoutColumnsResponse
        {
            PrintLayoutId = id,
            Columns = result.Columns,
            Unplaced = result.Unplaced > 0 ? result.Unplaced : null,
        };
        var answer = new PrintLayoutColumnsAnswer(response, Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(response))));
        _cache.Store(id, generation, layout.UpdatedAt, text, answer);

        return new PrintLayoutColumnsOutcome(answer, isPublic);
    }
}
