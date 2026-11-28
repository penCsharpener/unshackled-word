using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;

namespace UnshackledWord.Application.Features.AiKeys;

/// <summary>A wrong master key configuration: the API must not start. Messages name key ids, never values.</summary>
public sealed class AiKeyConfigurationException(string message) : Exception(message);

/// <summary>
/// Master keys for personal AI keys (section <c>AiKeys</c>, roadmap 0032): <c>ActiveKeyId</c>, <c>MasterKeys:&lt;id&gt;</c>
/// (base64, 32 bytes; env <c>UNSHACKLEDWORD_AiKeys__MasterKeys__k1</c> or the secrets JSON) and the optional
/// <c>MasterKeysFile</c> (Docker secret, one <c>id=base64</c> per line). File and config are merged. No key at all means
/// storage is disabled; anything invalid throws <see cref="AiKeyConfigurationException"/> at startup.
/// </summary>
public sealed partial class AiKeyOptions
{
    public const string SectionName = "AiKeys";
    public const int MasterKeyBytes = 32;

    public static readonly AiKeyOptions Disabled = new(null, new Dictionary<string, byte[]>());

    private readonly IReadOnlyDictionary<string, byte[]> _keys;

    private AiKeyOptions(string? activeKeyId, IReadOnlyDictionary<string, byte[]> keys)
    {
        ActiveKeyId = activeKeyId;
        _keys = keys;
    }

    public bool StorageEnabled => ActiveKeyId is not null;

    /// <summary>Id used for new and rewrapped rows; <c>null</c> when storage is disabled.</summary>
    public string? ActiveKeyId { get; }

    /// <summary>All configured ids (sorted), for the status endpoint and the startup log.</summary>
    public IReadOnlyList<string> KeyIds => _keys.Keys.Order(StringComparer.Ordinal).ToList();

    /// <summary>The 32 key bytes of an id; <c>null</c> for an unknown id. Only the cipher calls this.</summary>
    internal byte[]? MasterKey(string keyId) => _keys.GetValueOrDefault(keyId);

    /// <summary>Reads the section; <paramref name="readFile"/> returns the file text or <c>null</c> when it does not exist.</summary>
    public static AiKeyOptions From(IConfiguration configuration, Func<string, string?>? readFile = null)
    {
        readFile ??= path => File.Exists(path) ? File.ReadAllText(path) : null;
        var section = configuration.GetSection(SectionName);
        var entries = new List<(string Id, string Value, string Source)>();
        foreach (var child in section.GetSection("MasterKeys").GetChildren())
        {
            if (!string.IsNullOrWhiteSpace(child.Value))
            {
                entries.Add((child.Key, child.Value.Trim(), "AiKeys:MasterKeys"));
            }
        }

        var file = section["MasterKeysFile"];
        if (!string.IsNullOrWhiteSpace(file))
        {
            var text = readFile(file.Trim()) ?? throw new AiKeyConfigurationException($"AiKeys:MasterKeysFile '{file.Trim()}' does not exist.");
            var lineNumber = 0;
            foreach (var raw in text.Split('\n'))
            {
                lineNumber++;
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#'))
                {
                    continue;
                }

                var eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    throw new AiKeyConfigurationException($"AiKeys:MasterKeysFile line {lineNumber} is not 'id=base64'.");
                }

                entries.Add((line[..eq].Trim(), line[(eq + 1)..].Trim(), "AiKeys:MasterKeysFile"));
            }
        }

        var active = section["ActiveKeyId"]?.Trim();
        if (entries.Count == 0)
        {
            return Disabled;
        }

        var keys = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (id, value, source) in entries)
        {
            if (!KeyIdPattern().IsMatch(id))
            {
                throw new AiKeyConfigurationException($"{source}: a master key id does not match ^[a-z0-9]{{1,20}}$ (the id is not shown, it may be a pasted key).");
            }

            var bytes = Decode(value) ?? throw new AiKeyConfigurationException($"{source}: master key '{id}' is not valid base64.");
            if (bytes.Length != MasterKeyBytes)
            {
                throw new AiKeyConfigurationException($"{source}: master key '{id}' decodes to {bytes.Length} bytes, expected {MasterKeyBytes} (openssl rand -base64 32).");
            }

            if (keys.TryGetValue(id, out var existing))
            {
                if (!existing.AsSpan().SequenceEqual(bytes))
                {
                    throw new AiKeyConfigurationException($"Master key '{id}' is configured twice with different values (AiKeys:MasterKeys and AiKeys:MasterKeysFile).");
                }

                continue;
            }

            keys[id] = bytes;
        }

        if (string.IsNullOrEmpty(active))
        {
            if (keys.Count != 1)
            {
                throw new AiKeyConfigurationException($"AiKeys:ActiveKeyId is missing; it must name one of {string.Join(", ", keys.Keys.Order(StringComparer.Ordinal))}.");
            }

            active = keys.Keys.Single();
        }
        else if (!keys.ContainsKey(active))
        {
            throw new AiKeyConfigurationException($"AiKeys:ActiveKeyId '{Shorten(active)}' is not one of the configured master keys ({string.Join(", ", keys.Keys.Order(StringComparer.Ordinal))}).");
        }

        return new AiKeyOptions(active, keys);
    }

    /// <summary>For tests: options from raw key bytes.</summary>
    public static AiKeyOptions FromKeys(string activeKeyId, IReadOnlyDictionary<string, byte[]> keys)
    {
        if (!keys.ContainsKey(activeKeyId) || keys.Values.Any(k => k.Length != MasterKeyBytes))
        {
            throw new AiKeyConfigurationException("Invalid test master keys.");
        }

        return new AiKeyOptions(activeKeyId, new Dictionary<string, byte[]>(keys, StringComparer.Ordinal));
    }

    private static byte[]? Decode(string value)
    {
        var buffer = new byte[value.Length];
        return Convert.TryFromBase64String(value, buffer, out var written) ? buffer[..written] : null;
    }

    // A value that is not a valid id could be a pasted key; only echo it when it looks like an id.
    private static string Shorten(string id) => KeyIdPattern().IsMatch(id) ? id : "(not shown)";

    [GeneratedRegex("^[a-z0-9]{1,20}$")]
    private static partial Regex KeyIdPattern();
}
