using System.Data;
using CsvHelper.Configuration;
using Dapper;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Seed.GrammarForms;

/// <summary>One line of <c>assets/seed/grammar/form-glosses.csv</c> (roadmap 0037.8): one confirmed <c>LemmaFormGlosses</c> row without status, source, user and dates.</summary>
public sealed class GrammarFormGlossSeedLine
{
    public string LemmaKey { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Suffix { get; set; } = string.Empty;
    public string Gloss { get; set; } = string.Empty;
}

public sealed class GrammarFormGlossSeedLineMap : ClassMap<GrammarFormGlossSeedLine>
{
    public GrammarFormGlossSeedLineMap()
    {
        Map(x => x.LemmaKey).Index(0).Name("LemmaKey");
        Map(x => x.Code).Index(1).Name("Code");
        Map(x => x.Suffix).Index(2).Name("Suffix");
        Map(x => x.Gloss).Index(3).Name("Gloss");
    }
}

/// <summary>
/// Reads and applies the seed of the confirmed German form glosses (roadmap 0037.8). Only confirmed glosses are exported. Keyed by lemma key, code and suffix: an import
/// inserts missing glosses as confirmed (source human, user NULL) and replaces a local one only when it is not a confirmed human gloss (a proposal, a rejected or an AI
/// gloss), so a local human gloss is never overwritten; local glosses the file does not have stay. Every database method runs on a given connection and transaction so the
/// tests can roll back.
/// </summary>
public static class GrammarFormGlossesSeed
{
    public const string Kind = "grammar-form-glosses";

    public const string Inserted = "inserted";
    public const string Updated = "updated";
    public const string Unchanged = "unchanged";
    public const string Skipped = "skipped";

    public const string GlossesCount = "glosses";
    public const string SkippedList = "skippedRows";

    public static (byte[] Bytes, string Sha256) Serialize(IEnumerable<GrammarFormGlossSeedLine> lines) =>
        SeedCsv.Serialize<GrammarFormGlossSeedLine, GrammarFormGlossSeedLineMap>(lines);

    public static List<GrammarFormGlossSeedLine> Parse(byte[] bytes) => SeedCsv.Read<GrammarFormGlossSeedLine, GrammarFormGlossSeedLineMap>(bytes);

    public static async Task<List<GrammarFormGlossSeedLine>> ReadAsync(IDbConnection connection, IDbTransaction? transaction, CancellationToken token = default)
    {
        const string sql = """
                           SELECT "LemmaKey", "Code", "Suffix", "Gloss"
                           FROM "unshackled-word"."LemmaFormGlosses"
                           WHERE "Status" = 'confirmed'
                           ORDER BY "LemmaKey", "Code", "Suffix"
                           """;

        return (await connection.QueryAsync<GrammarFormGlossSeedLine>(new CommandDefinition(sql, transaction: transaction, cancellationToken: token))).ToList();
    }

    /// <summary>Trims the lines and drops the unusable ones (empty key fields, too long values, duplicate keys) with a problem text each.</summary>
    public static (List<GrammarFormGlossSeedLine> Lines, List<string> Problems) Validate(IEnumerable<GrammarFormGlossSeedLine> lines)
    {
        var valid = new List<GrammarFormGlossSeedLine>();
        var problems = new List<string>();
        foreach (var line in lines)
        {
            line.LemmaKey = (line.LemmaKey ?? string.Empty).Trim();
            line.Code = (line.Code ?? string.Empty).Trim();
            line.Suffix = (line.Suffix ?? string.Empty).Trim();
            line.Gloss = (line.Gloss ?? string.Empty).Trim();

            if (line.LemmaKey.Length is 0 or > 120 || line.Code.Length is 0 or > 30 || line.Suffix.Length > 4 || line.Gloss.Length is 0 or > 200)
            {
                problems.Add($"{line.LemmaKey} {line.Code}: empty or too long field");
                continue;
            }

            valid.Add(line);
        }

        var duplicates = valid.GroupBy(l => (l.LemmaKey, l.Code, l.Suffix)).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        foreach (var duplicate in duplicates)
        {
            problems.Add($"{duplicate.LemmaKey} {duplicate.Code}: duplicate line");
        }

        return ([.. valid.Where(l => !duplicates.Contains((l.LemmaKey, l.Code, l.Suffix)))], problems);
    }

    public static async Task<SeedStepReport> ImportAsync(IDbConnection connection, IDbTransaction transaction, IEnumerable<GrammarFormGlossSeedLine> lines,
        IProgress<string>? progress, CancellationToken token = default)
    {
        var (valid, problems) = Validate(lines);

        // A confirmed human gloss (also one of a maintainer typed locally) is never replaced; any other row is replaced when it differs
        const string upsert = """
                              INSERT INTO "unshackled-word"."LemmaFormGlosses" AS g ("LemmaKey", "Code", "Suffix", "Gloss", "Status", "Source", "UserId")
                              VALUES (@LemmaKey, @Code, @Suffix, @Gloss, 'confirmed', 'human', NULL)
                              ON CONFLICT ("LemmaKey", "Code", "Suffix") DO UPDATE
                                  SET "Gloss" = EXCLUDED."Gloss"
                                    , "Status" = 'confirmed'
                                    , "Source" = 'human'
                                    , "UserId" = NULL
                                    , "AgentRunId" = NULL
                                    , "UpdatedAt" = now()
                                  WHERE NOT (g."Status" = 'confirmed' AND g."Source" = 'human')
                              RETURNING (xmax = 0) AS "Inserted"
                              """;

        int inserted = 0, updated = 0;
        foreach (var line in valid)
        {
            var result = await connection.QueryFirstOrDefaultAsync<bool?>(new CommandDefinition(upsert, line, transaction, cancellationToken: token));
            switch (result)
            {
                case true:
                    inserted++;
                    break;
                case false:
                    updated++;
                    break;
            }
        }

        progress?.Report($"Form glosses: {inserted} inserted, {updated} updated, {valid.Count - inserted - updated} unchanged, {problems.Count} skipped");

        return new SeedStepReport { Kind = Kind, Action = "import" }
            .WithCount(Inserted, inserted)
            .WithCount(Updated, updated)
            .WithCount(Unchanged, valid.Count - inserted - updated)
            .WithCount(Skipped, problems.Count)
            .AddList(SkippedList, problems, p => p);
    }
}
