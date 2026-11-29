namespace UnshackledWord.Application.Features.AiKeys;

/// <summary>
/// Strict per-user limit of key tests (roadmap 0032.7): at most <see cref="PermitLimit"/> provider calls per user in a sliding
/// <see cref="Window"/>, shared by "Testen" and the test after every key save. In memory (singleton); a restart resets it, which is fine
/// for a check that spends no tokens. The general rate limiter never limits logged-in users, so this one lives in the slice.
/// </summary>
public sealed class AiKeyProbeLimiter
{
    public const int PermitLimit = 6;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    private readonly TimeProvider _time;
    private readonly Dictionary<int, Queue<DateTimeOffset>> _calls = [];
    private readonly Lock _lock = new();

    public AiKeyProbeLimiter(TimeProvider time)
    {
        _time = time;
    }

    /// <summary>Takes a permit for <paramref name="userId"/>; false when the user used all of them within the window.</summary>
    public bool TryAcquire(int userId)
    {
        var now = _time.GetUtcNow();
        lock (_lock)
        {
            if (!_calls.TryGetValue(userId, out var calls))
            {
                calls = new Queue<DateTimeOffset>();
                _calls[userId] = calls;
            }

            while (calls.Count > 0 && now - calls.Peek() >= Window)
            {
                calls.Dequeue();
            }

            if (calls.Count >= PermitLimit)
            {
                return false;
            }

            calls.Enqueue(now);
            return true;
        }
    }
}
