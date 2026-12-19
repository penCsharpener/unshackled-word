using System.Data;
using CsvHelper.Configuration;
using Dapper;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.GrammarForms;

namespace UnshackledWord.Infrastructure.Seed.GrammarForms;

/// <summary>
/// One line of <c>assets/seed/grammar/form-additions.csv</c> (roadmap 0037.6b): one <c>LemmaFormAdditions</c> row without id, user, run and dates, <c>confirmed</c> or
/// <c>proposed</c> (<see cref="Status"/>, roadmap 0037.10; files from before the column count as confirmed) with its <see cref="Origin"/> (<c>human</c> or <c>ai</c>; a
/// proposal is always <c>ai</c>). <see cref="Source"/> is the free-text reason.
/// </summary>
public sealed class GrammarFormAdditionSeedLine
{
    public string LemmaKey { get; set; } = string.Empty;
    public string Strongs { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Suffix { get; set; } = string.Empty;
    public string Form { get; set; } = string.Empty;
    public string FormKey { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string Status { get; set; } = GrammarFormAdditionStatus.Confirmed;
    public string Origin { get; set; } = GrammarFormAdditionOrigin.Human;
}

public sealed class GrammarFormAdditionSeedLineMap : ClassMap<GrammarFormAdditionSeedLine>
{
    public GrammarFormAdditionSeedLineMap()
    {
        Map(x => x.LemmaKey).Index(0).Name("LemmaKey");
        Map(x => x.Strongs).Index(1).Name("Strongs");
        Map(x => x.Code).Index(2).Name("Code");
        Map(x => x.Suffix).Index(3).Name("Suffix");
        Map(x => x.Form).Index(4).Name("Form");
        Map(x => x.FormKey).Index(5).Name("FormKey");
        Map(x => x.Source).Index(6).Name("Source");
        Map(x => x.Status).Index(7).Name("Status").Optional().Default(GrammarFormAdditionStatus.Confirmed);
        Map(x => x.Origin).Index(8).Name("Origin").Optional().Default(GrammarFormAdditionOrigin.Human);
    }
}

/// <summary>
/// Reads and applies the seed of the added forms (roadmap 0037.6b, status since 0037.10): confirmed additions and open AI proposals are exported, rejected ones never.
/// Keyed by lemma key, code, suffix and form key: an import inserts missing additions with status and origin of the line (user NULL) and changes an existing one only
/// while it is still proposed, so a local confirmed addition is never overwritten and a locally rejected one is not revived. Local additions the file does not have
/// stay. Afterwards the <c>added</c> rows of <c>LemmaForms</c> are refreshed for every group (confirmed additions only; a group that does not exist yet gets them with
/// the next rebuild). Every database method runs on a given connection and transaction so the tests can roll back.
/// </summary>
public static class GrammarFormAdditionsSeed
{
    public const string Kind = "grammar-form-additions";

    public const string Inserted = "inserted";
    public const string Updated = "updated";
    public const string Unchanged = "unchanged";
    public const string Skipped = "skipped";

    /// <summary>Rows written to <c>LemmaForms</c> as <c>Corpus = added</c> after the import.</summary>
    public const string AddedRows = "addedRows";

    public const string AdditionsCount = "additions";
    public const string ConfirmedCount = "confirmed";
    public const string ProposedCount = "proposed";
    public const string SkippedList = "skippedRows";

    public static (byte[] Bytes, string Sha256) Serialize(IEnumerable<GrammarFormAdditionSeedLine> lines) =>
        SeedCsv.Serialize<GrammarFormAdditionSeedLine, GrammarFormAdditionSeedLineMap>(lines);

    public static List<GrammarFormAdditionSeedLine> Parse(byte[] bytes) => SeedCsv.Read<GrammarFormAdditionSeedLine, GrammarFormAdditionSeedLineMap>(bytes);

    public static async Task<List<GrammarFormAdditionSeedLine>> ReadAsync(IDbConnection connection, IDbTransaction? transaction, CancellationToken token = default)
    {
        var additions = await GrammarFormAdditionStore.ListAsync(connection, transaction, null, token);

        return additions
            .Where(a => a.Status != GrammarFormAdditionStatus.Rejected)
            .Select(a => new GrammarFormAdditionSeedLine
            {
                LemmaKey = a.LemmaKey, Strongs = a.Strongs, Code = a.Code, Suffix = a.Suffix, Form = a.Form, FormKey = a.FormKey, Source = a.Source, Status = a.Status,
                Origin = a.Origin
            })
            .ToList();
    }

    /// <summary>Trims the lines and drops the unusable ones (empty key fields, too long values, duplicate keys) with a problem text each.</summary>
    public static (List<GrammarFormAdditionSeedLine> Lines, List<string> Problems) Validate(IEnumerable<GrammarFormAdditionSeedLine> lines)
    {
        var valid = new List<GrammarFormAdditionSeedLine>();
        var problems = new List<string>();
        foreach (var line in lines)
        {
            line.LemmaKey = line.LemmaKey.Trim();
            line.Strongs = line.Strongs.Trim();
            line.Code = line.Code.Trim();
            line.Suffix = (line.Suffix ?? string.Empty).Trim();
            line.Form = line.Form.Trim();
            line.FormKey = line.FormKey.Trim();
            line.Source = (line.Source ?? string.Empty).Trim();
            line.Status = string.IsNullOrWhiteSpace(line.Status) ? GrammarFormAdditionStatus.Confirmed : line.Status.Trim().ToLowerInvariant();
            line.Origin = string.IsNullOrWhiteSpace(line.Origin) ? GrammarFormAdditionOrigin.Human : line.Origin.Trim().ToLowerInvariant();

            var label = $"{line.LemmaKey} {line.Code} {line.Form}";
            if (line.LemmaKey.Length is 0 or > 120 || line.Strongs.Length is 0 or > 20 || line.Code.Length is 0 or > 30 || line.Suffix.Length > 4
                || line.Form.Length is 0 or > 100 || line.FormKey.Length is 0 or > 100 || line.Source.Length > 300)
            {
                problems.Add($"{label}: empty or too long field");
                continue;
            }

            if (line.Status is not (GrammarFormAdditionStatus.Confirmed or GrammarFormAdditionStatus.Proposed)
                || line.Origin is not (GrammarFormAdditionOrigin.Human or GrammarFormAdditionOrigin.Ai))
            {
                problems.Add($"{label}: unknown status or origin");
                continue;
            }

            // A proposal is always an AI one
            if (line.Status == GrammarFormAdditionStatus.Proposed)
            {
                line.Origin = GrammarFormAdditionOrigin.Ai;
            }

            valid.Add(line);
        }

        var duplicates = valid.GroupBy(l => (l.LemmaKey, l.Code, l.Suffix, l.FormKey)).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        foreach (var duplicate in duplicates)
        {
            problems.Add($"{duplicate.LemmaKey} {duplicate.Code} {duplicate.FormKey}: duplicate line");
        }

        return ([.. valid.Where(l => !duplicates.Contains((l.LemmaKey, l.Code, l.Suffix, l.FormKey)))], problems);
    }

    public static async Task<SeedStepReport> ImportAsync(IDbConnection connection, IDbTransaction transaction, IEnumerable<GrammarFormAdditionSeedLine> lines,
        IProgress<string>? progress, CancellationToken token = default)
    {
        var (valid, problems) = Validate(lines);

        // Only a local proposal is changed (a confirmed line confirms it); a confirmed addition is never overwritten, a rejected one never revived
        const string upsert = """
                              INSERT INTO "unshackled-word"."LemmaFormAdditions" AS a ("LemmaKey", "Strongs", "Code", "Suffix", "Form", "FormKey", "Source", "UserId",
                                                                                       "Status", "Origin")
                              VALUES (@LemmaKey, @Strongs, @Code, @Suffix, @Form, @FormKey, @Source, NULL, @Status, @Origin)
                              ON CONFLICT ("LemmaKey", "Code", "Suffix", "FormKey") DO UPDATE
                                  SET "Strongs" = EXCLUDED."Strongs"
                                    , "Form" = EXCLUDED."Form"
                                    , "Source" = EXCLUDED."Source"
                                    , "Status" = EXCLUDED."Status"
                                    , "Origin" = EXCLUDED."Origin"
                                    , "UserId" = NULL
                                    , "AgentRunId" = NULL
                                    , "UpdatedAt" = now()
                                  WHERE a."Status" = 'proposed'
                                    AND (a."Strongs", a."Form", a."Source", a."Status", a."Origin")
                                        IS DISTINCT FROM (EXCLUDED."Strongs", EXCLUDED."Form", EXCLUDED."Source", EXCLUDED."Status", EXCLUDED."Origin")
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

        var addedRows = await GrammarFormAdditionStore.RefreshAddedRowsAsync(connection, transaction, null, token);
        progress?.Report($"Added forms: {inserted} inserted, {updated} updated, {valid.Count - inserted - updated} unchanged, {problems.Count} skipped, {addedRows} rows in LemmaForms");

        return new SeedStepReport { Kind = Kind, Action = "import" }
            .WithCount(ConfirmedCount, valid.Count(l => l.Status == GrammarFormAdditionStatus.Confirmed))
            .WithCount(ProposedCount, valid.Count(l => l.Status == GrammarFormAdditionStatus.Proposed))
            .WithCount(Inserted, inserted)
            .WithCount(Updated, updated)
            .WithCount(Unchanged, valid.Count - inserted - updated)
            .WithCount(Skipped, problems.Count)
            .WithCount(AddedRows, addedRows)
            .AddList(SkippedList, problems, p => p);
    }
}
