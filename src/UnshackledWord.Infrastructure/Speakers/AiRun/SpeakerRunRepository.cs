using System.Data;
using System.Text.Json;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Features.Speakers.AiRun;
using UnshackledWord.Domain.Models.Study;

namespace UnshackledWord.Infrastructure.Speakers.AiRun;

/// <summary>A row of <c>SpeakerRunPassages</c>.</summary>
public sealed class SpeakerStoredPassage
{
    public int Id { get; set; }
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
    public int FromVerse { get; set; }
    public int ToVerse { get; set; }
    public string State { get; set; } = string.Empty;
    public string? Problem { get; set; }
    public string? Result { get; set; }

    public SpeakerRunPassage Passage => new(BibleBookId, Chapter, FromVerse, ToVerse);
}

public sealed class SpeakerStoredRun
{
    public string Selection { get; set; } = string.Empty;
    public int? BibleBookId { get; set; }
}

public sealed class SpeakerStoredItem
{
    public int Id { get; set; }
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
    public int FirstVerse { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string? Name { get; set; }
    public string? Confidence { get; set; }
    public string? Reason { get; set; }
}

public sealed class SpeakerCalibrationRunRow
{
    public int RunId { get; set; }
    public DateTime? FinishedAt { get; set; }
}

/// <summary>
/// Dapper access to the plan, the results and the proposals of <c>speaker-tag</c> runs (roadmap 0041.8b, migration 0085). The static methods run on a
/// given transaction so the database tests can roll back.
/// </summary>
public sealed class SpeakerRunRepository
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // the reader verses of the quoted words, and the positions that more than one STEP word stands at
    public const string Quotes = $"""
                                   WITH wanted AS (SELECT DISTINCT s."LxxRefId" FROM "unshackled-word"."SpeakerSourceWords" s)
                                      , {SpeakerOpenRepository.ReaderVerses}
                                      , shared AS (SELECT w."LxxRefId", w."PositionInVerse" "Position"
                                                   FROM "unshackled-word"."StepGreekWords" w
                                                   WHERE w."LxxRefId" >= 40000000
                                                   GROUP BY 1, 2
                                                   HAVING count(*) > 1
                                                   UNION ALL
                                                   SELECT w."LxxRefId", w."PositionInVerse"
                                                   FROM "unshackled-word"."StepHebrewWords" w
                                                   WHERE w."LxxRefId" < 40000000
                                                   GROUP BY 1, 2
                                                   HAVING count(*) > 1)
                                   SELECT r."HebRefId"
                                        , s."Origin"
                                        , s."SpeakerId"
                                        , COALESCE(cardinality(s."AltSpeakerIds") > 0, FALSE) "Alternative"
                                        , h."LxxRefId" IS NOT NULL "Shared"
                                        , count(*)::int4 "Words"
                                   FROM "unshackled-word"."SpeakerSourceWords" s
                                       JOIN reader r ON r."StepRef" = s."LxxRefId"
                                       LEFT JOIN shared h ON h."LxxRefId" = s."LxxRefId" AND h."Position" = s."Position"
                                   GROUP BY 1, 2, 3, 4, 5
                                   """;

    public const string TaggedVerses = $"""
                                        WITH wanted AS (SELECT DISTINCT t."LxxRefId"
                                                        FROM "unshackled-word"."SpeakerWordTags" t
                                                        WHERE t."Status" = 'confirmed')
                                           , {SpeakerOpenRepository.ReaderVerses}
                                        SELECT r."HebRefId" FROM reader r
                                        """;

    private const string PassageColumns = """
                                          "Id", "BibleBookId", "Chapter", "FromVerse", "ToVerse", "State", "Problem", "Result"::text "Result"
                                          """;

    private readonly IDbConnectionFactory _factory;

    public SpeakerRunRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<SpeakerCalibrationData> GetCalibrationDataAsync(CancellationToken token = default)
    {
        var quotes = await QueryAsync<SpeakerQuoteRow>(Quotes, null, token);
        var tagged = await QueryAsync<int>(TaggedVerses, null, token);
        return new SpeakerCalibrationData(quotes, tagged.ToHashSet());
    }

    public async Task<bool> HasActiveRunAsync(CancellationToken token = default) =>
        (await QueryAsync<bool>("""
            SELECT EXISTS (SELECT 1
                           FROM "unshackled-word"."AgentRuns" r
                           WHERE 1=1
                               AND r."Mode" = 'speaker-tag'
                               AND r."Status" IN ('queued', 'running', 'waiting-for-provider'))
            """, null, token))[0];

    public async Task CreatePlanAsync(int runId, string selection, int? bibleBookId, IReadOnlyList<SpeakerRunPassage> passages, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO "unshackled-word"."SpeakerTagRuns" ("AgentRunId", "Selection", "BibleBookId")
            VALUES (@RunId, @Selection, @BibleBookId)
            """, new { RunId = runId, Selection = selection, BibleBookId = bibleBookId }, transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO "unshackled-word"."SpeakerRunPassages" ("AgentRunId", "Ordinal", "BibleBookId", "Chapter", "FromVerse", "ToVerse")
            VALUES (@RunId, @Ordinal, @BibleBookId, @Chapter, @FromVerse, @ToVerse)
            """, passages.Select((p, i) => new { RunId = runId, Ordinal = i + 1, p.BibleBookId, p.Chapter, p.FromVerse, p.ToVerse }).ToList(), transaction,
            cancellationToken: token));

        transaction.Commit();
    }

    public async Task<SpeakerStoredRun?> GetRunAsync(int runId, CancellationToken token = default) =>
        (await QueryAsync<SpeakerStoredRun>("""
            SELECT "Selection", "BibleBookId"
            FROM "unshackled-word"."SpeakerTagRuns"
            WHERE "AgentRunId" = @RunId
            """, new { RunId = runId }, token)).FirstOrDefault();

    public Task<IReadOnlyList<SpeakerStoredPassage>> GetPassagesAsync(int runId, CancellationToken token = default) =>
        QueryAsync<SpeakerStoredPassage>($"""
            SELECT {PassageColumns}
            FROM "unshackled-word"."SpeakerRunPassages"
            WHERE "AgentRunId" = @RunId
            ORDER BY "Ordinal"
            """, new { RunId = runId }, token);

    /// <summary>A passage answered without a proposal: nothing left to ask, or a calibration.</summary>
    public async Task SetAnsweredAsync(int passageId, SpeakerPassageResult result, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        await SetAnsweredAsync(connection, null, passageId, result, token);
    }

    public async Task SetFailedAsync(IReadOnlyCollection<int> passageIds, string problem, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE "unshackled-word"."SpeakerRunPassages"
            SET "State" = 'failed'
              , "Problem" = @Problem
            WHERE "Id" = ANY(@Ids) AND "State" <> 'answered'
            """, new { Ids = passageIds.ToArray(), Problem = problem.Length > 300 ? problem[..300] : problem }, cancellationToken: token));
    }

    /// <summary>One task in one transaction under the chapter lock (05b "Storing an answer").</summary>
    public async Task StoreAsync(int passageId, AgentRunRecord run, SpeakerPackageTask task, IReadOnlyList<SpeakerAnswerItem> answers,
        IReadOnlyList<ChapterOriginalWordRow> originals, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        await StoreAsync(connection, transaction, passageId, run, task, answers, originals, token);

        transaction.Commit();
    }

    public static async Task<SpeakerPassageResult> StoreAsync(IDbConnection connection, IDbTransaction transaction, int passageId, AgentRunRecord run,
        SpeakerPackageTask task, IReadOnlyList<SpeakerAnswerItem> answers, IReadOnlyList<ChapterOriginalWordRow> originals, CancellationToken token = default)
    {
        var passage = task.Passage;
        await SpeakerTagRepository.LockChapterAsync(connection, transaction, passage.BibleBookId, passage.Chapter, token);
        var fresh = await SpeakerTagRepository.ReadValuesAsync(connection, transaction, passage.BibleBookId <= 39,
            task.Words.Select(w => w.Value.StepWordId).Distinct().ToList(), token);
        var plan = SpeakerItemPlanner.Plan(task, answers, fresh, originals);

        foreach (var item in plan.Items)
        {
            if (item.Proposal)
            {
                await SupersedeAsync(connection, transaction, item.Words, token);
            }

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO "unshackled-word"."SpeakerRunItems"
                    ("AgentRunId", "BibleBookId", "Chapter", "FirstVerse", "Kind", "SpeakerId", "Name", "Confidence", "Reason", "Words", "BaseHash", "State")
                VALUES (@RunId, @BibleBookId, @Chapter, @FirstVerse, @Kind, @SpeakerId, @Name, @Confidence, @Reason, @Words::jsonb, @BaseHash, @State)
                """, new
            {
                RunId = run.Id, passage.BibleBookId, passage.Chapter, item.FirstVerse, item.Answer.Kind, item.Answer.SpeakerId, item.Answer.Name,
                item.Answer.Confidence, item.Answer.Reason, Words = JsonSerializer.Serialize(item.Words, Json), item.BaseHash,
                State = item.Proposal ? "pending" : null,
            }, transaction, cancellationToken: token));

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO "unshackled-word"."SpeakerWordTags"
                    ("LxxRefId", "Position", "Occurrence", "Status", "SpeakerId", "WordHash", "Source", "AgentRunId", "UpdatedByUserId")
                VALUES (@LxxRefId, @Position, @Occurrence, 'proposed', @SpeakerId, @WordHash, 'ai', @RunId, @UserId)
                ON CONFLICT ("LxxRefId", "Position", "Occurrence", "Status") DO UPDATE
                    SET "SpeakerId" = EXCLUDED."SpeakerId"
                      , "WordHash" = EXCLUDED."WordHash"
                      , "AgentRunId" = EXCLUDED."AgentRunId"
                      , "UpdatedByUserId" = EXCLUDED."UpdatedByUserId"
                      , "UpdatedAt" = now()
                """, item.Changes.Where(c => c.After is not null)
                .Select(c => new { c.LxxRefId, c.Position, c.Occurrence, c.After!.SpeakerId, c.After.WordHash, RunId = run.Id, UserId = run.AiUserId })
                .ToList(), transaction, cancellationToken: token));
        }

        await SetAnsweredAsync(connection, transaction, passageId, plan.Result, token);

        return plan.Result;
    }

    // pending items that share a word go as a whole, with all their proposed rows
    private static async Task SupersedeAsync(IDbConnection connection, IDbTransaction transaction, IReadOnlyList<SpeakerProposalWord> words,
        CancellationToken token)
    {
        var superseded = (await connection.QueryAsync<string>(new CommandDefinition("""
            UPDATE "unshackled-word"."SpeakerRunItems" i
            SET "State" = 'superseded'
            WHERE 1=1
                AND i."State" = 'pending'
                AND EXISTS (SELECT 1
                            FROM jsonb_to_recordset(i."Words") w("lxxRefId" int4, "position" int4, "occurrence" int2)
                                JOIN unnest(@LxxRefIds, @Positions, @Occurrences) n("LxxRefId", "Position", "Occurrence")
                                    ON n."LxxRefId" = w."lxxRefId" AND n."Position" = w."position" AND n."Occurrence" = w."occurrence")
            RETURNING i."Words"::text
            """, new
        {
            LxxRefIds = words.Select(w => w.LxxRefId).ToArray(), Positions = words.Select(w => w.Position).ToArray(),
            Occurrences = words.Select(w => (int)w.Occurrence).ToArray(),
        }, transaction, cancellationToken: token))).AsList();

        var rows = superseded.SelectMany(json => JsonSerializer.Deserialize<List<SpeakerProposalWord>>(json, Json)!)
            .Select(w => new { w.LxxRefId, w.Position, w.Occurrence })
            .ToList();

        await connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM "unshackled-word"."SpeakerWordTags"
            WHERE 1=1
                AND "LxxRefId" = @LxxRefId
                AND "Position" = @Position
                AND "Occurrence" = @Occurrence
                AND "Status" = 'proposed'
            """, rows, transaction, cancellationToken: token));
    }

    private static Task SetAnsweredAsync(IDbConnection connection, IDbTransaction? transaction, int passageId, SpeakerPassageResult result,
        CancellationToken token) =>
        connection.ExecuteAsync(new CommandDefinition("""
            UPDATE "unshackled-word"."SpeakerRunPassages"
            SET "State" = 'answered'
              , "Problem" = NULL
              , "Result" = @Result::jsonb
            WHERE "Id" = @Id
            """, new { Id = passageId, Result = JsonSerializer.Serialize(result, Json) }, transaction, cancellationToken: token));

    public static SpeakerPassageResult? ReadResult(SpeakerStoredPassage passage) =>
        passage.Result is null ? null : JsonSerializer.Deserialize<SpeakerPassageResult>(passage.Result, Json);

    public Task<IReadOnlyList<SpeakerStoredItem>> GetOpenItemsAsync(int runId, int limit, CancellationToken token = default) =>
        QueryAsync<SpeakerStoredItem>("""
            SELECT "Id", "BibleBookId", "Chapter", "FirstVerse", "Kind", "Name", "Confidence", "Reason"
            FROM "unshackled-word"."SpeakerRunItems"
            WHERE 1=1
                AND "AgentRunId" = @RunId
                AND "Kind" IN ('unknown', 'invalid')
            ORDER BY "BibleBookId", "Chapter", "FirstVerse", "Id"
            LIMIT @Limit
            """, new { RunId = runId, Limit = limit }, token);

    public async Task<IReadOnlyDictionary<string, int>> GetStateCountsAsync(int runId, CancellationToken token = default) =>
        (await QueryAsync<(string State, int Count)>("""
            SELECT "State", count(*)::int4 "Count"
            FROM "unshackled-word"."SpeakerRunItems"
            WHERE "AgentRunId" = @RunId AND "State" IS NOT NULL
            GROUP BY "State"
            """, new { RunId = runId }, token)).ToDictionary(r => r.State, r => r.Count);

    /// <summary>The newest completed calibration run of the model and prompt version.</summary>
    public async Task<SpeakerCalibrationRunRow?> GetLatestCalibrationAsync(string model, string promptVersion, CancellationToken token = default) =>
        (await QueryAsync<SpeakerCalibrationRunRow>("""
            SELECT r."Id" "RunId", r."FinishedAt"
            FROM "unshackled-word"."AgentRuns" r
                JOIN "unshackled-word"."SpeakerTagRuns" s ON s."AgentRunId" = r."Id"
            WHERE 1=1
                AND s."Selection" = 'calibration'
                AND r."Status" = 'completed'
                AND r."Model" = @Model
                AND r."PromptVersion" = @PromptVersion
            ORDER BY r."Id" DESC
            LIMIT 1
            """, new { Model = model, PromptVersion = promptVersion }, token)).FirstOrDefault();

    private async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object? parameters, CancellationToken token)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return (await connection.QueryAsync<T>(new CommandDefinition(sql, parameters, cancellationToken: token))).AsList();
    }
}
