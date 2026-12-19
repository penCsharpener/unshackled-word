using System.Data;
using CsvHelper.Configuration;
using Dapper;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.GrammarForms;

namespace UnshackledWord.Infrastructure.Seed.GrammarForms;

/// <summary>One line of <c>assets/seed/grammar/form-additions.csv</c> (roadmap 0037.6b): one <c>LemmaFormAdditions</c> row without id, user and dates.</summary>
public sealed class GrammarFormAdditionSeedLine
{
    public string LemmaKey { get; set; } = string.Empty;
    public string Strongs { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Suffix { get; set; } = string.Empty;
    public string Form { get; set; } = string.Empty;
    public string FormKey { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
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
    }
}

/// <summary>
/// Reads and applies the seed of the added forms (roadmap 0037.6b). Keyed by lemma key, code, suffix and form key: an import inserts missing additions (user NULL),
/// updates Strong's variant, form and source of existing ones when they differ, and keeps local additions the file does not have. Afterwards the <c>added</c> rows of
/// <c>LemmaForms</c> are refreshed for every group (a group that does not exist yet gets them with the next rebuild). Every database method runs on a given
/// connection and transaction so the tests can roll back.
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
    public const string SkippedList = "skippedRows";

    public static (byte[] Bytes, string Sha256) Serialize(IEnumerable<GrammarFormAdditionSeedLine> lines) =>
        SeedCsv.Serialize<GrammarFormAdditionSeedLine, GrammarFormAdditionSeedLineMap>(lines);

    public static List<GrammarFormAdditionSeedLine> Parse(byte[] bytes) => SeedCsv.Read<GrammarFormAdditionSeedLine, GrammarFormAdditionSeedLineMap>(bytes);

    public static async Task<List<GrammarFormAdditionSeedLine>> ReadAsync(IDbConnection connection, IDbTransaction? transaction, CancellationToken token = default)
    {
        var additions = await GrammarFormAdditionStore.ListAsync(connection, transaction, null, token);

        return additions
            .Select(a => new GrammarFormAdditionSeedLine
            {
                LemmaKey = a.LemmaKey, Strongs = a.Strongs, Code = a.Code, Suffix = a.Suffix, Form = a.Form, FormKey = a.FormKey, Source = a.Source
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

            var label = $"{line.LemmaKey} {line.Code} {line.Form}";
            if (line.LemmaKey.Length is 0 or > 120 || line.Strongs.Length is 0 or > 20 || line.Code.Length is 0 or > 30 || line.Suffix.Length > 4
                || line.Form.Length is 0 or > 100 || line.FormKey.Length is 0 or > 100 || line.Source.Length > 300)
            {
                problems.Add($"{label}: empty or too long field");
                continue;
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

        const string upsert = """
                              INSERT INTO "unshackled-word"."LemmaFormAdditions" AS a ("LemmaKey", "Strongs", "Code", "Suffix", "Form", "FormKey", "Source", "UserId")
                              VALUES (@LemmaKey, @Strongs, @Code, @Suffix, @Form, @FormKey, @Source, NULL)
                              ON CONFLICT ("LemmaKey", "Code", "Suffix", "FormKey") DO UPDATE
                                  SET "Strongs" = EXCLUDED."Strongs"
                                    , "Form" = EXCLUDED."Form"
                                    , "Source" = EXCLUDED."Source"
                                    , "UpdatedAt" = now()
                                  WHERE (a."Strongs", a."Form", a."Source") IS DISTINCT FROM (EXCLUDED."Strongs", EXCLUDED."Form", EXCLUDED."Source")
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
            .WithCount(Inserted, inserted)
            .WithCount(Updated, updated)
            .WithCount(Unchanged, valid.Count - inserted - updated)
            .WithCount(Skipped, problems.Count)
            .WithCount(AddedRows, addedRows)
            .AddList(SkippedList, problems, p => p);
    }
}
