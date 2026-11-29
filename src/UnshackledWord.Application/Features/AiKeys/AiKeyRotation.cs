using System.Text.Json;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Domain.WebApi.UserAdmin;

namespace UnshackledWord.Application.Features.AiKeys;

/// <summary>Rows of one master key id (<c>UserAiKeys.MasterKeyId</c>).</summary>
public sealed record AiKeyMasterKeyCount(string MasterKeyId, int Rows);

/// <summary>One stored key of a user for the admin status: names, profile and master key id only.</summary>
public sealed record AiKeyHolderRow(int UserId, string DisplayName, string Profile, string MasterKeyId);

/// <summary>
/// A re-encrypted row. The write only lands while the row is still the one that was read (same old master key id, nonce and
/// <c>UpdatedAt</c>), so a concurrent save or a second rewrap is never overwritten.
/// </summary>
public sealed record AiKeyRewrap(int Id, string OldKeyId, byte[] OldNonce, DateTime UpdatedAt, SealedAiKey Sealed);

/// <summary>Master key rotation reads and writes of <c>UserAiKeys</c> (roadmap 0032.9).</summary>
public interface IAiKeyRotationRepository
{
    Task<IReadOnlyList<AiKeyMasterKeyCount>> CountByMasterKeyAsync(CancellationToken token = default);

    /// <summary>Every stored key with its owner's display name, ordered by name and profile; no key material.</summary>
    Task<IReadOnlyList<AiKeyHolderRow>> ListHoldersAsync(CancellationToken token = default);

    /// <summary>Up to <paramref name="limit"/> sealed rows not on <paramref name="activeKeyId"/> with an id above <paramref name="afterId"/>, ordered by id.</summary>
    Task<IReadOnlyList<StoredAiKey>> ListSealedNotOnAsync(string activeKeyId, int afterId, int limit, CancellationToken token = default);

    /// <summary>Writes one batch in one transaction; returns how many rows were still unchanged and got updated. <c>UpdatedAt</c> stays (same key, new wrapping).</summary>
    Task<int> RewrapBatchAsync(IReadOnlyList<AiKeyRewrap> batch, CancellationToken token = default);
}

/// <summary>Status and rewrap of the stored keys for a master key rotation ([03-key-storage.md], "Rotation").</summary>
public sealed class AiKeyRotation
{
    public const int BatchSize = 100;

    private readonly IAiKeyRotationRepository _repository;
    private readonly IAdminLogRepository _adminLog;
    private readonly AiKeyOptions _options;
    private readonly AiKeyCipher _cipher;

    public AiKeyRotation(IAiKeyRotationRepository repository, IAdminLogRepository adminLog, AiKeyOptions options, AiKeyCipher cipher)
    {
        _repository = repository;
        _adminLog = adminLog;
        _options = options;
        _cipher = cipher;
    }

    public async Task<AiKeyStorageStatus> StatusAsync(CancellationToken token = default)
    {
        var counts = await _repository.CountByMasterKeyAsync(token);
        var holders = await _repository.ListHoldersAsync(token);
        var configured = _options.KeyIds;

        return new AiKeyStorageStatus
        {
            StorageEnabled = _options.StorageEnabled,
            ActiveKeyId = _options.ActiveKeyId,
            ConfiguredKeyIds = configured,
            RowsPerMasterKey = counts
                .OrderBy(c => c.MasterKeyId, StringComparer.Ordinal)
                .Select(c => new AiKeyMasterKeyRows
                {
                    MasterKeyId = c.MasterKeyId,
                    Rows = c.Rows,
                    Configured = configured.Contains(c.MasterKeyId),
                    Active = c.MasterKeyId == _options.ActiveKeyId,
                })
                .ToList(),
            RowsToRewrap = counts.Where(c => c.MasterKeyId != _options.ActiveKeyId).Sum(c => c.Rows),
            Users = holders
                .GroupBy(h => (h.UserId, h.DisplayName))
                .Select(g => new AiKeyHolder
                {
                    UserId = g.Key.UserId,
                    DisplayName = g.Key.DisplayName,
                    Profiles = g.Select(h => new AiKeyHolderProfile { Profile = h.Profile, MasterKeyId = h.MasterKeyId }).ToList(),
                })
                .ToList(),
        };
    }

    /// <summary>
    /// Re-encrypts every row not on the active key id with the active key (fresh nonce, same AAD), one transaction per batch of
    /// <see cref="BatchSize"/>. Unreadable rows are counted and left untouched; rows changed meanwhile are skipped. Appends
    /// <c>ai_keys_rewrapped</c> with counts only. Null when storage is disabled.
    /// </summary>
    public async Task<AiKeyRewrapResponse?> RewrapAsync(int actorUserId, CancellationToken token = default)
    {
        if (_options.ActiveKeyId is not { } active)
        {
            return null;
        }

        int rewrapped = 0, failed = 0, skipped = 0, afterId = 0;
        while (true)
        {
            var rows = await _repository.ListSealedNotOnAsync(active, afterId, BatchSize, token);
            if (rows.Count == 0)
            {
                break;
            }

            afterId = rows[^1].Record.Id;
            var batch = new List<AiKeyRewrap>(rows.Count);
            foreach (var row in rows)
            {
                if (Reseal(row) is { } rewrap)
                {
                    batch.Add(rewrap);
                }
                else
                {
                    failed++;
                }
            }

            if (batch.Count > 0)
            {
                var written = await _repository.RewrapBatchAsync(batch, token);
                rewrapped += written;
                skipped += batch.Count - written;
            }
        }

        var remaining = (await _repository.CountByMasterKeyAsync(token)).Where(c => c.MasterKeyId != active).Sum(c => c.Rows);
        var details = JsonSerializer.Serialize(new { activeKeyId = active, rewrapped, failed, skipped, remaining });
        await _adminLog.AppendAsync(new AdminLogEntry(actorUserId, AdminLogActions.AiKeysRewrapped, DetailsJson: details), token: token);

        return new AiKeyRewrapResponse { ActiveKeyId = active, Rewrapped = rewrapped, Failed = failed, Skipped = skipped, Remaining = remaining };
    }

    private AiKeyRewrap? Reseal(StoredAiKey row)
    {
        var record = row.Record;
        var context = new AiKeyContext(record.UserId, record.Profile, record.Kind, record.Host);
        AiSecret secret;
        try
        {
            secret = _cipher.Decrypt(row.Sealed, context);
        }
        catch (AiKeyUnreadableException)
        {
            return null;
        }

        return new AiKeyRewrap(record.Id, row.Sealed.KeyId, row.Sealed.Nonce, record.UpdatedAt, _cipher.Encrypt(secret, context));
    }
}
