using System.Data;
using Dapper;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Seed.Speakers;

/// <summary>
/// Applies the speaker files to <c>Speakers</c> and <c>SpeakerSourceNames</c> (roadmap 0041.2): upsert by <c>Key</c> and <c>SourceName</c>, so existing ids never
/// change and a second run writes nothing. Rows the files no longer hold are kept and listed. Speakers created in the app (<c>CreatedByUserId</c>) are never changed;
/// a speaker of the files whose rank one of them holds gets the next free rank instead.
/// </summary>
public static class SpeakerSeed
{
    public const string Kind = "speakers";
    public const string SpeakersInserted = "speakersInserted";
    public const string SpeakersUpdated = "speakersUpdated";
    public const string SourceNamesInserted = "sourceNamesInserted";
    public const string SourceNamesUpdated = "sourceNamesUpdated";
    public const string SpeakersNotInFile = "speakersNotInFile";
    public const string SourceNamesNotInFile = "sourceNamesNotInFile";

    public static List<SpeakerSeedLine> ParseSpeakers(byte[] bytes) => SeedCsv.Read<SpeakerSeedLine, SpeakerSeedLineMap>(bytes);

    public static List<SpeakerSourceNameSeedLine> ParseSourceNames(byte[] bytes) => SeedCsv.Read<SpeakerSourceNameSeedLine, SpeakerSourceNameSeedLineMap>(bytes);

    /// <summary>Throws when a key, a rank or a source name appears twice, or a source name points to a key the speakers file lacks.</summary>
    public static void Validate(IReadOnlyCollection<SpeakerSeedLine> speakers, IReadOnlyCollection<SpeakerSourceNameSeedLine> sourceNames)
    {
        RequireUnique(speakers.Select(s => s.Key), "speaker key");
        RequireUnique(speakers.Where(s => s.ColorRank is not null).Select(s => s.ColorRank!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)), "colour rank");
        RequireUnique(sourceNames.Select(s => s.SourceName), "source name");

        var keys = speakers.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        var unknown = sourceNames.FirstOrDefault(s => !keys.Contains(s.Key));
        if (unknown is not null)
        {
            throw new InvalidDataException($"Source name '{unknown.SourceName}' points to the unknown speaker '{unknown.Key}'.");
        }
    }

    private static void RequireUnique(IEnumerable<string> values, string what)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var duplicate = values.FirstOrDefault(v => !seen.Add(v));
        if (duplicate is not null)
        {
            throw new InvalidDataException($"Duplicate {what} '{duplicate}' in the speaker seed.");
        }
    }

    public static async Task<SeedStepReport> ImportAsync(IDbConnection connection, IDbTransaction transaction, IReadOnlyList<SpeakerSeedLine> speakers,
        IReadOnlyList<SpeakerSourceNameSeedLine> sourceNames, CancellationToken token)
    {
        Validate(speakers, sourceNames);

        var local = (await connection.QueryAsync<(int Id, string Key, string NameDe, string NameEn, int? ColorRank, int? CreatedByUserId)>(Command("""
            SELECT "Id", "Key", "NameDe", "NameEn", "ColorRank", "CreatedByUserId"
            FROM "unshackled-word"."Speakers"
            """, null, transaction, token))).ToDictionary(s => s.Key, StringComparer.Ordinal);

        var created = local.Values.Where(s => s.CreatedByUserId is not null).ToList();
        speakers = AroundCreatedRanks(speakers, created.Where(c => c.ColorRank is not null).Select(c => c.ColorRank!.Value).ToHashSet(),
            local.Values.Where(s => s.CreatedByUserId is null && s.ColorRank is not null).ToDictionary(s => s.Key, s => s.ColorRank!.Value, StringComparer.Ordinal),
            local.Values.Max(s => s.ColorRank) ?? -1);
        speakers = speakers.Where(s => !local.TryGetValue(s.Key, out var row) || row.CreatedByUserId is null).ToList();

        var inserts = speakers.Where(s => !local.ContainsKey(s.Key)).ToList();
        var updates = speakers
            .Where(s => local.TryGetValue(s.Key, out var row) && (row.NameDe != s.NameDe || row.NameEn != s.NameEn || row.ColorRank != s.ColorRank))
            .ToList();
        var keys = speakers.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        var removed = local.Values.Where(s => s.CreatedByUserId is null && !keys.Contains(s.Key)).OrderBy(s => s.Key, StringComparer.Ordinal).ToList();

        // a kept speaker that the files no longer hold must give up a rank that a speaker of the files now has
        var ranks = speakers.Where(s => s.ColorRank is not null).Select(s => s.ColorRank!.Value).ToHashSet();
        var blocking = removed.Where(s => s.ColorRank is { } rank && ranks.Contains(rank)).Select(s => new { s.Id }).ToList();
        await connection.ExecuteAsync(Command("""
            UPDATE "unshackled-word"."Speakers"
            SET "ColorRank" = NULL
            WHERE "Id" = @Id
            """, blocking, transaction, token));

        await connection.ExecuteAsync(Command("""
            UPDATE "unshackled-word"."Speakers"
            SET "NameDe" = @NameDe,
                "NameEn" = @NameEn,
                "ColorRank" = @ColorRank
            WHERE "Key" = @Key
            """, updates, transaction, token));

        await connection.ExecuteAsync(Command("""
            INSERT INTO "unshackled-word"."Speakers" ("Key", "NameDe", "NameEn", "ColorRank")
            VALUES (@Key, @NameDe, @NameEn, @ColorRank)
            """, inserts, transaction, token));

        var ids = (await connection.QueryAsync<(string Key, int Id)>(Command("""
            SELECT "Key", "Id"
            FROM "unshackled-word"."Speakers"
            """, null, transaction, token))).ToDictionary(s => s.Key, s => s.Id, StringComparer.Ordinal);

        var localNames = (await connection.QueryAsync<(string SourceName, int SpeakerId)>(Command("""
            SELECT "SourceName", "SpeakerId"
            FROM "unshackled-word"."SpeakerSourceNames"
            """, null, transaction, token))).ToDictionary(s => s.SourceName, s => s.SpeakerId, StringComparer.Ordinal);

        var rows = sourceNames.Select(s => new { s.SourceName, SpeakerId = ids[s.Key] }).ToList();
        var nameInserts = rows.Where(r => !localNames.ContainsKey(r.SourceName)).ToList();
        var nameUpdates = rows.Where(r => localNames.TryGetValue(r.SourceName, out var id) && id != r.SpeakerId).ToList();
        var names = rows.Select(r => r.SourceName).ToHashSet(StringComparer.Ordinal);
        var removedNames = localNames.Keys.Where(n => !names.Contains(n)).Order(StringComparer.Ordinal).ToList();

        await connection.ExecuteAsync(Command("""
            INSERT INTO "unshackled-word"."SpeakerSourceNames" ("SourceName", "SpeakerId")
            VALUES (@SourceName, @SpeakerId)
            """, nameInserts, transaction, token));

        await connection.ExecuteAsync(Command("""
            UPDATE "unshackled-word"."SpeakerSourceNames"
            SET "SpeakerId" = @SpeakerId
            WHERE "SourceName" = @SourceName
            """, nameUpdates, transaction, token));

        return new SeedStepReport { Kind = Kind, Action = "import" }
            .WithCount(SpeakersInserted, inserts.Count)
            .WithCount(SpeakersUpdated, updates.Count)
            .WithCount(SourceNamesInserted, nameInserts.Count)
            .WithCount(SourceNamesUpdated, nameUpdates.Count)
            .AddList(SpeakersNotInFile, removed, s => s.Key)
            .AddList(SourceNamesNotInFile, removedNames, n => n);
    }

    /// <summary>
    /// Speakers of the files that want a rank of a speaker created in the app: they keep the rank they have here, a new one gets the next free rank.
    /// </summary>
    private static IReadOnlyList<SpeakerSeedLine> AroundCreatedRanks(IReadOnlyList<SpeakerSeedLine> speakers, IReadOnlySet<int> createdRanks,
        IReadOnlyDictionary<string, int> localRanks, int highestLocalRank)
    {
        if (createdRanks.Count == 0)
        {
            return speakers;
        }

        var next = Math.Max(highestLocalRank, speakers.Max(s => s.ColorRank) ?? -1);
        var result = new List<SpeakerSeedLine>(speakers.Count);
        foreach (var line in speakers)
        {
            if (line.ColorRank is { } rank && createdRanks.Contains(rank))
            {
                var kept = localRanks.TryGetValue(line.Key, out var own) ? own : ++next;
                result.Add(new SpeakerSeedLine { Key = line.Key, NameDe = line.NameDe, NameEn = line.NameEn, ColorRank = kept });
            }
            else
            {
                result.Add(line);
            }
        }

        return result;
    }

    private static CommandDefinition Command(string sql, object? parameters, IDbTransaction transaction, CancellationToken token) =>
        new(sql, parameters, transaction, cancellationToken: token);
}
