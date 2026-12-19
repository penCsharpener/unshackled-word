using System.Data;
using CsvHelper.Configuration;
using Dapper;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Seed.GrammarForms;

/// <summary>
/// One line of <c>assets/seed/grammar/form-glosses.csv</c> (roadmap 0037.8): one <c>LemmaFormGlosses</c> row, <c>confirmed</c> or <c>proposed</c> (<see cref="Status"/>; files from
/// before the column count as confirmed) with its <see cref="Source"/> (<c>human</c> or <c>ai</c>; a proposal is always <c>ai</c>), without user and dates.
/// </summary>
public sealed class GrammarFormGlossSeedLine
{
    public string LemmaKey { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Suffix { get; set; } = string.Empty;
    public string Gloss { get; set; } = string.Empty;
    public string Status { get; set; } = GrammarFormGlossesSeed.Confirmed;
    public string Source { get; set; } = GrammarFormGlossesSeed.Human;
}

public sealed class GrammarFormGlossSeedLineMap : ClassMap<GrammarFormGlossSeedLine>
{
    public GrammarFormGlossSeedLineMap()
    {
        Map(x => x.LemmaKey).Index(0).Name("LemmaKey");
        Map(x => x.Code).Index(1).Name("Code");
        Map(x => x.Suffix).Index(2).Name("Suffix");
        Map(x => x.Gloss).Index(3).Name("Gloss");
        Map(x => x.Status).Index(4).Name("Status").Optional().Default(GrammarFormGlossesSeed.Confirmed);
        Map(x => x.Source).Index(5).Name("Source").Optional().Default(GrammarFormGlossesSeed.Human);
    }
}

/// <summary>
/// Reads and applies the seed of the German form glosses (roadmap 0037.8): confirmed glosses and open AI proposals are exported, rejected ones never. Keyed by lemma key,
/// code and suffix: an import inserts a missing confirmed gloss with the source of the line (user NULL) and replaces a local one only when it is not a confirmed human gloss,
/// so a local human gloss is never overwritten. A proposed line is written as proposed/ai only where no local gloss exists or the local one is still proposed: a local
/// confirmed gloss stays and a locally rejected one is not revived. Local glosses the file does not have stay. Every database method runs on a given connection and transaction so the
/// tests can roll back.
/// </summary>
public static class GrammarFormGlossesSeed
{
    public const string Kind = "grammar-form-glosses";

    public const string Confirmed = "confirmed";
    public const string Proposed = "proposed";
    public const string Human = "human";
    public const string Ai = "ai";

    public const string Inserted = "inserted";
    public const string Updated = "updated";
    public const string Unchanged = "unchanged";
    public const string Skipped = "skipped";

    public const string GlossesCount = "glosses";
    public const string ConfirmedCount = "confirmed";
    public const string ProposedCount = "proposed";
    public const string SkippedList = "skippedRows";

    public static (byte[] Bytes, string Sha256) Serialize(IEnumerable<GrammarFormGlossSeedLine> lines) =>
        SeedCsv.Serialize<GrammarFormGlossSeedLine, GrammarFormGlossSeedLineMap>(lines);

    public static List<GrammarFormGlossSeedLine> Parse(byte[] bytes) => SeedCsv.Read<GrammarFormGlossSeedLine, GrammarFormGlossSeedLineMap>(bytes);

    public static async Task<List<GrammarFormGlossSeedLine>> ReadAsync(IDbConnection connection, IDbTransaction? transaction, CancellationToken token = default)
    {
        const string sql = """
                           SELECT "LemmaKey", "Code", "Suffix", "Gloss", "Status", "Source"
                           FROM "unshackled-word"."LemmaFormGlosses"
                           WHERE "Status" IN ('confirmed', 'proposed')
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
            line.Status = string.IsNullOrWhiteSpace(line.Status) ? Confirmed : line.Status.Trim().ToLowerInvariant();
            line.Source = string.IsNullOrWhiteSpace(line.Source) ? Human : line.Source.Trim().ToLowerInvariant();

            if (line.LemmaKey.Length is 0 or > 120 || line.Code.Length is 0 or > 30 || line.Suffix.Length > 4 || line.Gloss.Length is 0 or > 200)
            {
                problems.Add($"{line.LemmaKey} {line.Code}: empty or too long field");
                continue;
            }

            if (line.Status is not (Confirmed or Proposed) || line.Source is not (Human or Ai))
            {
                problems.Add($"{line.LemmaKey} {line.Code}: unknown status or source");
                continue;
            }

            // A proposal is always an AI one
            if (line.Status == Proposed)
            {
                line.Source = Ai;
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
        const string upsertConfirmed = """
                                       INSERT INTO "unshackled-word"."LemmaFormGlosses" AS g ("LemmaKey", "Code", "Suffix", "Gloss", "Status", "Source", "UserId")
                                       VALUES (@LemmaKey, @Code, @Suffix, @Gloss, 'confirmed', @Source, NULL)
                                       ON CONFLICT ("LemmaKey", "Code", "Suffix") DO UPDATE
                                           SET "Gloss" = EXCLUDED."Gloss"
                                             , "Status" = 'confirmed'
                                             , "Source" = EXCLUDED."Source"
                                             , "UserId" = NULL
                                             , "AgentRunId" = NULL
                                             , "UpdatedAt" = now()
                                           WHERE NOT (g."Status" = 'confirmed' AND g."Source" = 'human')
                                             AND (g."Gloss", g."Status", g."Source") IS DISTINCT FROM (EXCLUDED."Gloss", EXCLUDED."Status", EXCLUDED."Source")
                                           RETURNING (xmax = 0) AS "Inserted"
                                       """;

        // A proposal only fills a gap or refreshes a local proposal: never a confirmed gloss, never a rejected one
        const string upsertProposed = """
                                      INSERT INTO "unshackled-word"."LemmaFormGlosses" AS g ("LemmaKey", "Code", "Suffix", "Gloss", "Status", "Source", "UserId")
                                      VALUES (@LemmaKey, @Code, @Suffix, @Gloss, 'proposed', 'ai', NULL)
                                      ON CONFLICT ("LemmaKey", "Code", "Suffix") DO UPDATE
                                          SET "Gloss" = EXCLUDED."Gloss"
                                            , "UserId" = NULL
                                            , "AgentRunId" = NULL
                                            , "UpdatedAt" = now()
                                          WHERE g."Status" = 'proposed' AND g."Gloss" <> EXCLUDED."Gloss"
                                      RETURNING (xmax = 0) AS "Inserted"
                                      """;

        int inserted = 0, updated = 0;
        foreach (var line in valid)
        {
            var result = await connection.QueryFirstOrDefaultAsync<bool?>(new CommandDefinition(line.Status == Proposed ? upsertProposed : upsertConfirmed, line, transaction, cancellationToken: token));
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
            .WithCount(ConfirmedCount, valid.Count(l => l.Status == Confirmed))
            .WithCount(ProposedCount, valid.Count(l => l.Status == Proposed))
            .WithCount(Inserted, inserted)
            .WithCount(Updated, updated)
            .WithCount(Unchanged, valid.Count - inserted - updated)
            .WithCount(Skipped, problems.Count)
            .AddList(SkippedList, problems, p => p);
    }
}
