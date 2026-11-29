using System.Security.Cryptography;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.UserAdmin;

namespace UnshackledWord.Application.Tests.Features.AiKeys;

public class AiKeyRotationTests
{
    private readonly Dictionary<string, byte[]> _masterKeys = new()
    {
        ["k1"] = RandomNumberGenerator.GetBytes(32),
        ["k2"] = RandomNumberGenerator.GetBytes(32),
    };

    private readonly IAdminLogRepository _adminLog = Substitute.For<IAdminLogRepository>();
    private readonly FakeStore _store = new();

    // Generated per test run; never a real key.
    private static string Plain(int i) => $"uwtest-{i:D4}-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12));

    private AiKeyOptions Options(string active, params string[] ids) =>
        AiKeyOptions.FromKeys(active, ids.ToDictionary(id => id, id => _masterKeys[id]));

    private AiKeyRotation Rotation(AiKeyOptions options) => new(_store, _adminLog, options, new AiKeyCipher(options));

    /// <summary>Stores <paramref name="count"/> keys encrypted with <paramref name="options"/>' active key; returns the plain values by row id.</summary>
    private Dictionary<int, string> Seed(AiKeyOptions options, int count)
    {
        var cipher = new AiKeyCipher(options);
        var plains = new Dictionary<int, string>();
        for (var i = 0; i < count; i++)
        {
            var record = new AiKeyRecord { UserId = 10 + i, Profile = "ollama", Kind = "ollama", Host = "ollama.com", Last4 = "abcd", UpdatedAt = DateTime.UtcNow };
            var plain = Plain(i);
            var id = _store.Add(record, cipher.Encrypt(AiSecret.From(plain), Context(record)));
            plains[id] = plain;
        }

        return plains;
    }

    private static AiKeyContext Context(AiKeyRecord r) => new(r.UserId, r.Profile, r.Kind, r.Host);

    private void ShouldAllDecrypt(AiKeyOptions options, Dictionary<int, string> plains)
    {
        var cipher = new AiKeyCipher(options);
        foreach (var (id, plain) in plains)
        {
            var row = _store.Get(id);
            cipher.Decrypt(row.Sealed, Context(row.Record)).Use(v => v).ShouldBe(plain);
        }
    }

    [Fact]
    public async Task RowsOnK1_StillDecrypt_AfterK2BecomesActive()
    {
        var plains = Seed(Options("k1", "k1"), 2);

        ShouldAllDecrypt(Options("k2", "k1", "k2"), plains);
        var status = await Rotation(Options("k2", "k1", "k2")).StatusAsync(TestContext.Current.CancellationToken);

        status.ActiveKeyId.ShouldBe("k2");
        status.ConfiguredKeyIds.ShouldBe(["k1", "k2"]);
        status.RowsPerMasterKey.Single().MasterKeyId.ShouldBe("k1");
        status.RowsPerMasterKey.Single().Rows.ShouldBe(2);
        status.RowsPerMasterKey.Single().Active.ShouldBeFalse();
        status.RowsToRewrap.ShouldBe(2);
        status.Users.Count.ShouldBe(2);
        status.Users[0].Profiles.Single().Profile.ShouldBe("ollama");
    }

    [Fact]
    public async Task Rewrap_MovesEveryRowToK2_InBatches_AndTheyDecryptWithK1Removed()
    {
        var plains = Seed(Options("k1", "k1"), AiKeyRotation.BatchSize * 2 + 5);
        var oldNonces = _store.Rows.ToDictionary(r => r.Record.Id, r => r.Sealed.Nonce);

        var result = await Rotation(Options("k2", "k1", "k2")).RewrapAsync(1, TestContext.Current.CancellationToken);

        result.ShouldNotBeNull();
        result.Rewrapped.ShouldBe(plains.Count);
        result.Failed.ShouldBe(0);
        result.Skipped.ShouldBe(0);
        result.Remaining.ShouldBe(0);
        _store.BatchSizes.ShouldBe([AiKeyRotation.BatchSize, AiKeyRotation.BatchSize, 5]);
        _store.Rows.ShouldAllBe(r => r.Sealed.KeyId == "k2");
        _store.Rows.ShouldAllBe(r => !r.Sealed.Nonce.SequenceEqual(oldNonces[r.Record.Id]));
        ShouldAllDecrypt(Options("k2", "k2"), plains);

        var status = await Rotation(Options("k2", "k2")).StatusAsync(TestContext.Current.CancellationToken);
        status.RowsPerMasterKey.Single().MasterKeyId.ShouldBe("k2");
        status.RowsToRewrap.ShouldBe(0);
    }

    [Fact]
    public async Task Rewrap_LogsCountsOnly()
    {
        var plains = Seed(Options("k1", "k1"), 2);
        var tails = plains.Values.Select(p => p.Substring(p.Length - 8)).ToList();

        await Rotation(Options("k2", "k1", "k2")).RewrapAsync(1, TestContext.Current.CancellationToken);

        await _adminLog.Received(1).AppendAsync(
            Arg.Is<AdminLogEntry>(e => e.ActorUserId == 1 && e.Action == AdminLogActions.AiKeysRewrapped && e.TargetUserId == null
                                       && e.DetailsJson.Contains("\"rewrapped\":2") && e.DetailsJson.Contains("\"failed\":0")
                                       && tails.All(t => !e.DetailsJson.Contains(t))),
            null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Rewrap_UndecryptableRow_IsCountedAsFailed_AndLeftUntouched()
    {
        var plains = Seed(Options("k1", "k1"), 2);
        var orphanOptions = AiKeyOptions.FromKeys("k0", new Dictionary<string, byte[]> { ["k0"] = RandomNumberGenerator.GetBytes(32) });
        var orphanRecord = new AiKeyRecord { UserId = 99, Profile = "ollama", Kind = "ollama", Host = "ollama.com", Last4 = "abcd", UpdatedAt = DateTime.UtcNow };
        var orphanId = _store.Add(orphanRecord, new AiKeyCipher(orphanOptions).Encrypt(AiSecret.From(Plain(99)), Context(orphanRecord)));
        var before = _store.Get(orphanId).Sealed;

        var result = await Rotation(Options("k2", "k1", "k2")).RewrapAsync(1, TestContext.Current.CancellationToken);

        result!.Rewrapped.ShouldBe(2);
        result.Failed.ShouldBe(1);
        result.Remaining.ShouldBe(1);
        _store.Get(orphanId).Sealed.ShouldBeSameAs(before);
        ShouldAllDecrypt(Options("k2", "k2"), plains);
    }

    [Fact]
    public async Task Rewrap_RowChangedBetweenReadAndWrite_IsSkipped_AndTheNewerVersionStays()
    {
        var plains = Seed(Options("k1", "k1"), 3);
        var replacedId = plains.Keys.First();
        var options = Options("k2", "k1", "k2");
        // A concurrent rewrap (or a save) lands after this run read the batch.
        var concurrent = new AiKeyCipher(options).Encrypt(AiSecret.From(plains[replacedId]), Context(_store.Get(replacedId).Record));
        _store.BeforeWrite = () => _store.Replace(replacedId, concurrent);

        var result = await Rotation(options).RewrapAsync(1, TestContext.Current.CancellationToken);

        result!.Rewrapped.ShouldBe(2);
        result.Skipped.ShouldBe(1);
        _store.Get(replacedId).Sealed.ShouldBeSameAs(concurrent);
        ShouldAllDecrypt(Options("k2", "k2"), plains);
    }

    [Fact]
    public async Task TwoRewrapsAtOnce_WriteEveryRowOnce_AndAllRowsDecrypt()
    {
        var plains = Seed(Options("k1", "k1"), AiKeyRotation.BatchSize + 20);
        var options = Options("k2", "k1", "k2");

        var results = await Task.WhenAll(
            Task.Run(() => Rotation(options).RewrapAsync(1, TestContext.Current.CancellationToken)),
            Task.Run(() => Rotation(options).RewrapAsync(2, TestContext.Current.CancellationToken)));

        results.Sum(r => r!.Rewrapped).ShouldBe(plains.Count);
        results.Sum(r => r!.Failed).ShouldBe(0);
        _store.Rows.ShouldAllBe(r => r.Sealed.KeyId == "k2");
        ShouldAllDecrypt(Options("k2", "k2"), plains);
    }

    [Fact]
    public async Task Rewrap_WithStorageDisabled_ReturnsNull_AndLogsNothing()
    {
        var result = await new AiKeyRotation(_store, _adminLog, AiKeyOptions.Disabled, new AiKeyCipher(AiKeyOptions.Disabled)).RewrapAsync(1, TestContext.Current.CancellationToken);

        result.ShouldBeNull();
        await _adminLog.DidNotReceiveWithAnyArgs().AppendAsync(default!);
    }

    /// <summary>In-memory <c>UserAiKeys</c> with the same conditional write as <c>AiKeySql.Rewrap</c> (old key id, nonce and UpdatedAt).</summary>
    private sealed class FakeStore : IAiKeyRotationRepository
    {
        private readonly Lock _lock = new();
        private readonly SortedDictionary<int, StoredAiKey> _rows = new();
        private int _nextId = 1;

        public List<int> BatchSizes { get; } = [];
        public Action? BeforeWrite { get; set; }

        public IReadOnlyList<StoredAiKey> Rows
        {
            get
            {
                lock (_lock)
                {
                    return _rows.Values.ToList();
                }
            }
        }

        public int Add(AiKeyRecord record, SealedAiKey sealedKey)
        {
            lock (_lock)
            {
                var id = _nextId++;
                _rows[id] = new StoredAiKey(WithId(record, id, sealedKey.KeyId), sealedKey);
                return id;
            }
        }

        public StoredAiKey Get(int id)
        {
            lock (_lock)
            {
                return _rows[id];
            }
        }

        public void Replace(int id, SealedAiKey sealedKey)
        {
            lock (_lock)
            {
                var row = _rows[id];
                _rows[id] = new StoredAiKey(WithId(row.Record, id, sealedKey.KeyId), sealedKey);
            }
        }

        public Task<IReadOnlyList<AiKeyMasterKeyCount>> CountByMasterKeyAsync(CancellationToken token = default)
        {
            lock (_lock)
            {
                return Task.FromResult<IReadOnlyList<AiKeyMasterKeyCount>>(_rows.Values.GroupBy(r => r.Sealed.KeyId).Select(g => new AiKeyMasterKeyCount(g.Key, g.Count())).ToList());
            }
        }

        public Task<IReadOnlyList<AiKeyHolderRow>> ListHoldersAsync(CancellationToken token = default)
        {
            lock (_lock)
            {
                return Task.FromResult<IReadOnlyList<AiKeyHolderRow>>(_rows.Values.Select(r => new AiKeyHolderRow(r.Record.UserId, $"User {r.Record.UserId}", r.Record.Profile, r.Sealed.KeyId)).ToList());
            }
        }

        public Task<IReadOnlyList<StoredAiKey>> ListSealedNotOnAsync(string activeKeyId, int afterId, int limit, CancellationToken token = default)
        {
            lock (_lock)
            {
                return Task.FromResult<IReadOnlyList<StoredAiKey>>(_rows.Values.Where(r => r.Sealed.KeyId != activeKeyId && r.Record.Id > afterId).Take(limit).ToList());
            }
        }

        public async Task<int> RewrapBatchAsync(IReadOnlyList<AiKeyRewrap> batch, CancellationToken token = default)
        {
            await Task.Yield();
            BeforeWrite?.Invoke();
            BeforeWrite = null;
            lock (_lock)
            {
                BatchSizes.Add(batch.Count);
                var written = 0;
                foreach (var w in batch)
                {
                    if (_rows.TryGetValue(w.Id, out var row) && row.Sealed.KeyId == w.OldKeyId && row.Sealed.Nonce.SequenceEqual(w.OldNonce) && row.Record.UpdatedAt == w.UpdatedAt)
                    {
                        _rows[w.Id] = new StoredAiKey(WithId(row.Record, w.Id, w.Sealed.KeyId), w.Sealed);
                        written++;
                    }
                }

                return written;
            }
        }

        private static AiKeyRecord WithId(AiKeyRecord r, int id, string keyId) => new()
        {
            Id = id, UserId = r.UserId, Profile = r.Profile, Kind = r.Kind, Host = r.Host, MasterKeyId = keyId, Last4 = r.Last4,
            CreatedAt = r.CreatedAt, UpdatedAt = r.UpdatedAt,
        };
    }
}
