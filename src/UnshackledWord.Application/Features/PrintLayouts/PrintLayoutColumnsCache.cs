using System.Collections.Concurrent;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Application.Features.PrintLayouts;

/// <summary>Reads the whole Elb1871 text (about 723,000 words) in reading order.</summary>
public interface IPrintBibleTextReader
{
    Task<IEnumerable<PrintTextWord>> ReadAsync(CancellationToken token = default);
}

/// <summary>A finished answer and the hash of its content.</summary>
public sealed record PrintLayoutColumnsAnswer(PrintLayoutColumnsResponse Response, string Hash);

/// <summary>
/// Singleton (roadmap 0040.9): the Elb1871 text and, per edition, the finished answer. The text is read again after a setup step in this
/// process (<see cref="ISeedDataChanged"/>) and otherwise after <see cref="TextLifetime"/>, as for the lemma list of the Grammatik page, so
/// that an import from another process (SeedDb, migration) shows up; if nothing differs, the old text and the answers stay. An answer
/// belongs to one text and one <c>UpdatedAt</c> of its edition: a write must bump <c>PrintLayouts.UpdatedAt</c> or call
/// <see cref="Invalidate"/>.
/// </summary>
public sealed class PrintLayoutColumnsCache : ISeedDataChanged
{
    public static readonly TimeSpan TextLifetime = TimeSpan.FromMinutes(5);

    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ConcurrentDictionary<int, Entry> _answers = new();
    private readonly ConcurrentDictionary<int, int> _generations = new();
    private Loaded? _loaded;

    public PrintLayoutColumnsCache(TimeProvider time)
    {
        _time = time;
    }

    public async Task<PrintBibleText> GetTextAsync(IPrintBibleTextReader reader, CancellationToken token = default)
    {
        if (Fresh() is { } ready) return ready;

        await _gate.WaitAsync(token);
        try
        {
            if (Fresh() is { } loaded) return loaded;

            var text = PrintBibleText.Create(await reader.ReadAsync(token));
            // An empty database (before the setup page) is not cached, so the next call reads the imported words.
            if (text.Count == 0) return text;

            if (_loaded is { } old && old.Text.SameAs(text))
            {
                text = old.Text;
            }

            _loaded = new Loaded(text, _time.GetUtcNow() + TextLifetime);

            return text;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Take it before reading what an answer is made of, and hand it to <see cref="Store"/>.</summary>
    public int Generation(int printLayoutId) => _generations.GetValueOrDefault(printLayoutId);

    public PrintLayoutColumnsAnswer? Find(int printLayoutId, DateTimeOffset updatedAt, PrintBibleText text) =>
        _answers.TryGetValue(printLayoutId, out var entry) && entry.UpdatedAt == updatedAt && ReferenceEquals(entry.Text, text)
        && entry.Generation == Generation(printLayoutId)
            ? entry.Answer
            : null;

    public void Store(int printLayoutId, int generation, DateTimeOffset updatedAt, PrintBibleText text, PrintLayoutColumnsAnswer answer) =>
        _answers[printLayoutId] = new Entry(generation, updatedAt, text, answer);

    /// <summary>Forget the answer of an edition (its recorded pages or settings changed).</summary>
    public void Invalidate(int printLayoutId)
    {
        _generations.AddOrUpdate(printLayoutId, 1, (_, generation) => generation + 1);
        _answers.TryRemove(printLayoutId, out _);
    }

    public Task SeedDataChangedAsync(string stepKey, CancellationToken token)
    {
        if (_loaded is { } loaded)
        {
            _loaded = loaded with { Until = DateTimeOffset.MinValue };
        }

        return Task.CompletedTask;
    }

    private PrintBibleText? Fresh() => _loaded is { } loaded && _time.GetUtcNow() < loaded.Until ? loaded.Text : null;

    private sealed record Loaded(PrintBibleText Text, DateTimeOffset Until);

    private sealed record Entry(int Generation, DateTimeOffset UpdatedAt, PrintBibleText Text, PrintLayoutColumnsAnswer Answer);
}
