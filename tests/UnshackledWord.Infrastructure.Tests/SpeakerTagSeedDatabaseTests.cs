using System.Data;
using System.Text;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Seed.Speakers;
using UnshackledWord.Infrastructure.Speakers;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0041.9 against a real Postgres with STEP words and the Elberfelder text (John 3): the export holds only the own layer, a round trip restores it
/// and a second import changes nothing, decisions made here are kept. Every test runs in one rolled-back transaction on emptied speaker tables. Skipped
/// without <c>UNSHACKLEDWORD_TEST_POSTGRES</c> or without that data.
/// </summary>
[Collection("speaker-database")]
public class SpeakerTagSeedDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const string Listed = "seed-test-jesus";
    private const string SourceOnly = "zz-source-only";
    private const int Verse = 43003016;
    private static readonly HashSet<string> ListedKeys = [Listed, SourceOnly, "seed-test-other"];
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed record Word(int Id, int Position, string Hash);

    private sealed class Context
    {
        public required IDbConnection Connection { get; init; }
        public required IDbTransaction Transaction { get; init; }
        public required int UserId { get; init; }
        public required Dictionary<string, int> Speakers { get; init; }
        public required List<Word> Words { get; init; }

        public Task<int> Execute(string sql, object? parameters = null) => Connection.ExecuteAsync(sql, parameters, Transaction);

        public async Task<List<T>> Query<T>(string sql, object? parameters = null) => (await Connection.QueryAsync<T>(sql, parameters, Transaction)).ToList();

        public Task<SpeakerTagSeedData> Export() => SpeakerTagSeed.ReadAsync(Connection, Transaction, ListedKeys, Token);

        public Task<SeedStepReport> Import(SpeakerTagSeedData data) => SpeakerTagSeed.ImportAsync(Connection, Transaction, data, Token);

        /// <summary>Confirmed tags, proposed rows and items as text, without ids and times.</summary>
        public async Task<List<string>> State() => await Query<string>("""
            SELECT concat_ws('|', 'tag', t."LxxRefId", t."Position", t."Occurrence", t."Status", s."Key", t."WordHash", t."Source")
            FROM "unshackled-word"."SpeakerWordTags" t LEFT JOIN "unshackled-word"."Speakers" s ON s."Id" = t."SpeakerId"
            UNION ALL
            SELECT concat_ws('|', 'item', "BibleBookId", "Chapter", "FirstVerse", "Kind", "SpeakerId", "Name", "Confidence", "Reason", "State", "FinalSpeakerId", "BaseHash", "Words"::text)
            FROM "unshackled-word"."SpeakerRunItems"
            UNION ALL
            SELECT concat_ws('|', 'speaker', "Key", "NameDe", "ColorRank", "AppCreated") FROM "unshackled-word"."Speakers"
            ORDER BY 1
            """);

        public async Task Set(int word, string? speaker, string source = "human", int? userId = null)
        {
            var w = Words[word];
            await Execute("""
                INSERT INTO "unshackled-word"."SpeakerWordTags" ("LxxRefId", "Position", "Occurrence", "Status", "SpeakerId", "WordHash", "Source", "UpdatedByUserId")
                VALUES (@Verse, @Position, 0, 'confirmed', @Speaker, @Hash, @source, @userId)
                ON CONFLICT ("LxxRefId", "Position", "Occurrence", "Status") DO UPDATE SET "SpeakerId" = EXCLUDED."SpeakerId", "UpdatedByUserId" = EXCLUDED."UpdatedByUserId"
                """, new { Verse, w.Position, Speaker = speaker is null ? (int?)null : Speakers[speaker], w.Hash, source, userId });
        }

        /// <summary>An item over the words as a run would store it, with a proposed row per word while it is pending.</summary>
        public async Task Item(string kind, string? state, string? speaker, int from, int to, int? userId = null)
        {
            var words = Words[from..(to + 1)];
            var id = speaker is null ? (int?)null : Speakers[speaker];
            var json = "[" + string.Join(',', words.Select(w =>
                $$$"""{"lxxRefId":{{{Verse}}},"position":{{{w.Position}}},"occurrence":0,"verse":16,"addressOccurrence":0,"before":{"speakerId":{{{Speakers[SourceOnly]}}},"alternativeIds":[],"origin":"source"}}""")) + "]";
            await Execute("""
                INSERT INTO "unshackled-word"."SpeakerRunItems"
                    ("BibleBookId", "Chapter", "FirstVerse", "Kind", "SpeakerId", "Name", "Confidence", "Reason", "Words", "BaseHash", "State", "DecidedByUserId", "DecidedAt")
                VALUES (43, 3, 16, @kind, @id, @Name, 'high', 'weil, so', @json::jsonb, repeat('0', 64), @state, @userId,
                        CASE WHEN @state IN ('accepted', 'changed', 'rejected') THEN now() END)
                """, new { kind, id, Name = kind == "unknown" ? "ein Jünger" : null, json, state, userId });
            if (state == "pending")
            {
                foreach (var w in words)
                {
                    await Execute("""
                        INSERT INTO "unshackled-word"."SpeakerWordTags" ("LxxRefId", "Position", "Occurrence", "Status", "SpeakerId", "WordHash", "Source")
                        VALUES (@Verse, @Position, 0, 'proposed', @id, @Hash, 'ai')
                        """, new { Verse, w.Position, id, w.Hash });
                }
            }
        }

        public Task Empty() => Execute("""
            DELETE FROM "unshackled-word"."SpeakerWordTags";
            DELETE FROM "unshackled-word"."SpeakerRunItems";
            DELETE FROM "unshackled-word"."Speakers" WHERE "AppCreated";
            """);
    }

    private static async Task WithDataAsync(Func<Context, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        await using var transaction = await connection.BeginTransactionAsync(Token);

        var words = (await connection.QueryAsync<(int Id, int Position, string Text)>("""
            SELECT DISTINCT ON ("PositionInVerse") "Id", "PositionInVerse", "Greek" FROM "unshackled-word"."StepGreekWords" WHERE "LxxRefId" = @Verse
            ORDER BY "PositionInVerse", "Id"
            """, new { Verse }, transaction))
            .Select(w => new Word(w.Id, w.Position, UnshackledWord.Application.Features.Seed.Anchoring.SourceKey.Hash(w.Text))).ToList();
        var text = await connection.ExecuteScalarAsync<bool>("""SELECT EXISTS (SELECT 1 FROM "unshackled-word"."Elb1871Words" WHERE "HebRefId" = @Verse)""", new { Verse },
            transaction);
        Assert.SkipWhen(words.Count < 10 || !text, "The database has no STEP words and text of John 3.");

        await connection.ExecuteAsync("""
            DELETE FROM "unshackled-word"."SpeakerTagProposals";
            DELETE FROM "unshackled-word"."SpeakerTagAudit";
            DELETE FROM "unshackled-word"."SpeakerRunItems";
            DELETE FROM "unshackled-word"."SpeakerWordTags";
            DELETE FROM "unshackled-word"."SpeakerSourceWords";
            DELETE FROM "unshackled-word"."SpeakerSourceNames";
            DELETE FROM "unshackled-word"."Speakers";
            """, transaction: transaction);
        var userId = await connection.ExecuteScalarAsync<int>("""
            INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
            VALUES ('geheim-seed@example.org', 'geheim-seed@example.org', 'Geheimname')
            RETURNING "Id"
            """, transaction: transaction);
        var speakers = new Dictionary<string, int>();
        foreach (var (key, rank) in new[] { (Listed, (int?)null), (SourceOnly, 0), ("seed-test-other", 1) })
        {
            speakers[key] = await connection.ExecuteScalarAsync<int>(
                """INSERT INTO "unshackled-word"."Speakers" ("Key", "NameDe", "NameEn", "ColorRank") VALUES (@key, @key, @key, @rank) RETURNING "Id" """,
                new { key, rank }, transaction);
        }

        var context = new Context { Connection = connection, Transaction = transaction, UserId = userId, Speakers = speakers, Words = words };
        await context.Execute("""
            INSERT INTO "unshackled-word"."SpeakerSourceWords" ("LxxRefId", "Position", "Occurrence", "SpeakerId", "Origin")
            SELECT @Verse, p, 0, @Speaker, 'span' FROM unnest(@Positions) p
            """, new { Verse, Speaker = speakers[SourceOnly], Positions = words.Select(w => w.Position).ToArray() });
        var created = await SpeakerTagRepository.CreateAsync(connection, transaction, "Testfigur", "seed test figure", userId, Token);
        context.Speakers[created!.Key] = created.Id;

        await test(context);

        await transaction.RollbackAsync(Token);
    }

    private static async Task FillAsync(Context c)
    {
        await c.Set(0, Listed, userId: c.UserId);
        await c.Set(1, null, userId: c.UserId);
        await c.Set(2, "seed-test-figure", userId: c.UserId);
        await c.Item("speaker", "pending", Listed, 3, 4);
        await c.Item("speaker", "rejected", "seed-test-other", 5, 5, c.UserId);
        await c.Item("speaker", "accepted", Listed, 6, 6, c.UserId);
        await c.Item("unknown", null, null, 7, 8);
        await c.Item("speaker", "superseded", Listed, 9, 9);
    }

    private static string Text(SpeakerTagSeedData data) => Encoding.UTF8.GetString(SpeakerTagSeedFiles.Serialize(data.Tags).Bytes)
        + Encoding.UTF8.GetString(SpeakerTagSeedFiles.Serialize(data.Items).Bytes) + Encoding.UTF8.GetString(SpeakerTagSeedFiles.Serialize(data.AppSpeakers).Bytes);

    [Fact]
    public Task The_export_holds_the_own_layer_only_and_no_user() => WithDataAsync(async c =>
    {
        await FillAsync(c);

        var data = await c.Export();

        data.Tags.Count.ShouldBe(5);
        data.Items.Count.ShouldBe(4);
        data.AppSpeakers.Select(s => s.Key).ShouldBe(["seed-test-figure"]);
        Text(data).ShouldNotContain(SourceOnly);
        Text(data).ShouldNotContain("Geheimname");
        Text(data).ShouldNotContain("geheim-seed");
        foreach (var sql in new[] { SpeakerTagSeed.ExportTagsSql, SpeakerTagSeed.ExportItemsSql, SpeakerTagSeed.ExportSpeakersSql })
        {
            sql.ShouldNotContain("SpeakerSource");
            sql.ShouldNotContain("Users");
            sql.ShouldNotContain("UserId");
        }
    });

    [Fact]
    public Task A_round_trip_restores_the_layer_and_a_second_import_changes_nothing() => WithDataAsync(async c =>
    {
        await FillAsync(c);
        var data = await c.Export();
        await c.Empty();

        var first = await c.Import(data);
        var state = await c.State();
        var second = await c.Import(data);

        first.Counts[SpeakerTagSeed.Inserted].ShouldBe(3);
        first.Counts[SpeakerTagSeed.ProposalsInserted].ShouldBe(2);
        first.Counts[SpeakerTagSeed.ItemsInserted].ShouldBe(4);
        first.Counts[SpeakerTagSeed.SpeakersInserted].ShouldBe(1);
        first.Counts[SpeakerTagSeed.Skipped].ShouldBe(0);
        second.Counts.Where(kv => kv.Key is not (SpeakerTagSeed.Unchanged or SpeakerTagSeed.ItemsUnchanged)).ShouldAllBe(kv => kv.Value == 0);
        (await c.State()).ShouldBe(state);
        Text(await c.Export()).ShouldBe(Text(data));

        // before is the source value again, and the hash is that of the words without own tags
        var hashes = await c.Query<(string State, string Hash, string Words)>(
            """SELECT "State", "BaseHash", "Words"::text FROM "unshackled-word"."SpeakerRunItems" WHERE "State" = 'pending' """);
        var values = await c.Query<SpeakerStepValueRow>(SpeakerChapterSql.GreekValues, new { Ids = new[] { c.Words[3].Id, c.Words[4].Id } });
        hashes.Single().Hash.ShouldBe(SpeakerProposalRules.BaseHash(values.OrderBy(v => v.Position).Select(v => v with { HasTag = false })));
        hashes.Single().Words.ShouldContain($"\"speakerId\": {c.Speakers[SourceOnly]}");
        (await c.Query<string>("""SELECT DISTINCT "Action" FROM "unshackled-word"."SpeakerTagAudit" WHERE "UserId" IS NULL ORDER BY 1"""))
            .ShouldBe(["tags_imported"]);
    });

    [Fact]
    public Task Decisions_made_here_are_kept_and_nothing_is_deleted() => WithDataAsync(async c =>
    {
        await FillAsync(c);
        var data = await c.Export();
        await c.Empty();
        await c.Import(data);

        // here: another speaker for word 0, word 1 removed, word 2 as the import wrote it, one own tag the files lack, the pending item rejected
        await c.Set(0, "seed-test-other", userId: c.UserId);
        await SpeakerTagRepository.ApplyAsync(c.Connection, c.Transaction, new SpeakerTagWrite(false, 43, 3, c.UserId, "tags_reset"), [c.Words[1].Id],
            SpeakerTagRules.Reset, Token);
        await c.Set(12, Listed, userId: c.UserId);
        await c.Execute("""
            UPDATE "unshackled-word"."SpeakerRunItems" SET "State" = 'rejected', "DecidedByUserId" = @UserId, "DecidedAt" = now() WHERE "State" = 'pending';
            DELETE FROM "unshackled-word"."SpeakerWordTags" WHERE "Status" = 'proposed';
            """, new { c.UserId });
        data.Tags.Single(t => t.Status == "confirmed" && t.Position == c.Words[2].Position).Speaker = Listed;
        var before = await c.State();

        var report = await c.Import(data);

        report.Counts[SpeakerTagSeed.Kept].ShouldBe(2);
        report.Counts[SpeakerTagSeed.Updated].ShouldBe(1);
        report.Counts[SpeakerTagSeed.ItemsKept].ShouldBe(1);
        report.Counts[SpeakerTagSeed.ProposalsInserted].ShouldBe(0);
        report.Counts[SpeakerTagSeed.ProposalsKept].ShouldBe(2);
        (await c.State()).Count.ShouldBe(before.Count);
        (await c.Query<int>("""SELECT "SpeakerId" FROM "unshackled-word"."SpeakerWordTags" WHERE "Position" = @p AND "Status" = 'confirmed' """,
            new { p = c.Words[0].Position })).ShouldBe([c.Speakers["seed-test-other"]]);
    });

    [Fact]
    public Task A_pending_item_takes_the_decision_of_the_files() => WithDataAsync(async c =>
    {
        await c.Item("speaker", "pending", Listed, 3, 4);
        var data = await c.Export();
        foreach (var line in data.Items)
        {
            line.State = "rejected";
        }

        var report = await c.Import(data with { Tags = [] });

        report.Counts[SpeakerTagSeed.ItemsUpdated].ShouldBe(1);
        (await c.Query<string>("""SELECT "State" FROM "unshackled-word"."SpeakerRunItems" """)).ShouldBe(["rejected"]);
        (await c.Query<int>("""SELECT count(*)::int4 FROM "unshackled-word"."SpeakerWordTags" """)).ShouldBe([0]);
    });

    [Fact]
    public Task Changed_words_and_unknown_speakers_are_skipped_and_a_broken_file_writes_nothing() => WithDataAsync(async c =>
    {
        await FillAsync(c);
        var data = await c.Export();
        await c.Empty();
        data.Tags[0].WordHash = "00000000";
        data.Tags[1].Speaker = "seed-test-nobody";

        var broken = data with { Items = [.. data.Items, new SpeakerRunItemSeedLine()] };
        await Should.ThrowAsync<InvalidDataException>(() => c.Import(broken));
        (await c.Query<int>("""SELECT count(*)::int4 FROM "unshackled-word"."SpeakerWordTags" """)).ShouldBe([0]);
        var report = await c.Import(data);

        report.Counts[SpeakerTagSeed.Skipped].ShouldBe(2);
        report.Counts[SpeakerTagSeed.Inserted].ShouldBe(1);
    });

    [Fact]
    public Task Without_the_source_nothing_is_written() => WithDataAsync(async c =>
    {
        await FillAsync(c);
        var data = await c.Export();
        await c.Empty();
        await c.Execute("""DELETE FROM "unshackled-word"."SpeakerSourceWords" """);

        var report = await c.Import(data);

        (report.Skipped, report.Reason).ShouldBe((true, SeedSkipReason.SpeakersMissing));
    });

    [Fact]
    public Task An_app_speaker_keeps_its_rank_and_a_list_speaker_moves_on() => WithDataAsync(async c =>
    {
        var data = await c.Export();
        await c.Empty();
        // meanwhile the list has a speaker with the rank of the created one (2)
        await c.Execute("""INSERT INTO "unshackled-word"."Speakers" ("Key", "NameDe", "NameEn", "ColorRank") VALUES ('seed-test-new', 'n', 'n', 2)""");

        await c.Import(data);
        await c.Execute("SET CONSTRAINTS ALL IMMEDIATE");

        (await c.Query<(string Key, int Rank)>("""SELECT "Key", "ColorRank" FROM "unshackled-word"."Speakers" WHERE "ColorRank" >= 2 ORDER BY 2"""))
            .ShouldBe([("seed-test-figure", 2), ("seed-test-new", 3)]);
    });
}
