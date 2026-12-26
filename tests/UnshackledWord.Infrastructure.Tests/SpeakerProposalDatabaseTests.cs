using Dapper;
using Npgsql;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Infrastructure.Speakers;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0041.7 against a real Postgres: one pending suggestion per user and range, invisible while pending, accept writes tag and audit, stale, and
/// (gap of 0041.6) a proposed tag is not shown. Rolled back; skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("speaker-database")]
public class SpeakerProposalDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const int Verse = 43999002;

    [Fact]
    public async Task Suggestions_are_unique_invisible_and_accepted_once()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");
        var token = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(token);
        await using var transaction = await connection.BeginTransactionAsync(token);

        var userId = await connection.ExecuteScalarAsync<int>("""
            INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
            VALUES ('speaker-proposal@example.org', 'speaker-proposal@example.org', 'speaker-proposal')
            RETURNING "Id"
            """, transaction: transaction);
        var speakerId = await connection.ExecuteScalarAsync<int>("""
            INSERT INTO "unshackled-word"."Speakers" ("Key", "NameDe", "NameEn") VALUES ('speaker-proposal-test', 'test', 'test') RETURNING "Id"
            """, transaction: transaction);
        var wordId = await connection.ExecuteScalarAsync<int>("""
            INSERT INTO "unshackled-word"."StepGreekWords" ("Id", "LxxRefId", "PositionInVerse", "Greek", "GreekNoDiacritics", "Transliteration",
                "English", "Gloss", "Lemma", "LemmaNoDiacritics", "Editions", "Type", "DisambiguatedStrongs", "Morphology",
                "IsInNestleAland", "IsInTextusReceptus", "IsInOther")
            VALUES ((SELECT COALESCE(max("Id"), 0) + 1 FROM "unshackled-word"."StepGreekWords"), @Verse, 1, 'λόγος', '', '', '', '', '', '', '', '', '', '', true, true, false)
            RETURNING "Id"
            """, new { Verse }, transaction);
        int[] ids = [wordId];

        var mapping = Substitute.For<IVerseMappingRepository>();
        mapping.GetChapterOriginalWordsAsync(false, 43, 999, Arg.Any<CancellationToken>())
            .Returns([new ChapterOriginalWordRow { Id = wordId, HebRefId = Verse, Position = 1 }]);
        var words = Substitute.For<ISpeakerChapterRepository>();
        words.GetGermanRowsAsync(43, 999, 200, Arg.Any<CancellationToken>()).Returns([]);
        words.GetStepValuesAsync(false, Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns(_ => SpeakerTagRepository.ReadValuesAsync(connection, transaction, false, ids, token));
        words.GetSpeakersAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>()).Returns([]);
        var reader = new SpeakerChapterReadService(words, mapping);
        async Task<int> VisibleRanges() => (await reader.GetChapterAsync(43, 999, 200, token: token))!.Original.Count;

        await connection.ExecuteAsync("""
            INSERT INTO "unshackled-word"."SpeakerWordTags" ("LxxRefId", "Position", "Occurrence", "Status", "SpeakerId", "WordHash", "Source")
            VALUES (@Verse, 1, 0, 'proposed', @speakerId, @hash, 'ai')
            """, new { Verse, speakerId, hash = UnshackledWord.Application.Features.Seed.Anchoring.SourceKey.Hash("λόγος") }, transaction);
        (await VisibleRanges()).ShouldBe(0);

        var address = new SpeakerWordRef(Verse, 1, 0);
        var target = new SpeakerProposalTarget(userId, 43, 999, address, address);
        var snapshot = new SpeakerProposalWord(Verse, 1, 0, 2, 0, null, new SpeakerValue(speakerId, [], "own"));

        Task<SpeakerProposalRecord?> Suggest() => SpeakerProposalRepository.ProposeAsync(connection, transaction, target, ids,
            rows => new SpeakerProposalPlan(false, new SpeakerProposalDraft(false, speakerId, SpeakerProposalRules.BaseHash(rows), [snapshot])), token);

        var first = (await Suggest())!;
        var second = (await Suggest())!;
        var states = await connection.QueryAsync<string>("""
            SELECT "State" FROM "unshackled-word"."SpeakerTagProposals" WHERE "UserId" = @userId ORDER BY "Id"
            """, new { userId }, transaction);
        states.ShouldBe(["superseded", "pending"]);
        (await VisibleRanges()).ShouldBe(0);
        second.Words.Single().After!.SpeakerId.ShouldBe(speakerId);

        await transaction.SaveAsync("duplicate", token);
        await Should.ThrowAsync<PostgresException>(() => connection.ExecuteAsync("""
            INSERT INTO "unshackled-word"."SpeakerTagProposals" ("BibleBookId", "Chapter", "FirstLxxRefId", "FirstPosition", "FirstOccurrence",
                "LastLxxRefId", "LastPosition", "LastOccurrence", "BaseHash", "Words", "UserId")
            VALUES (43, 999, @Verse, 1, 0, @Verse, 1, 0, 'x', '[]', @userId)
            """, new { Verse, userId }, transaction));
        await transaction.RollbackAsync("duplicate", token);

        Task<SpeakerProposalDecision> Accept(int id) => SpeakerProposalRepository.AcceptAsync(connection, transaction, id, userId, ids, Plan(second.BaseHash), token);

        (await Accept(first.Id)).Status.ShouldBe(SpeakerDecisionStatus.NotPending);
        (await Accept(second.Id)).Status.ShouldBe(SpeakerDecisionStatus.Ok);
        (await VisibleRanges()).ShouldBe(1);
        (await Accept(second.Id)).Status.ShouldBe(SpeakerDecisionStatus.NotPending);
        var audit = await connection.QueryAsync<string>("""
            SELECT "Action" FROM "unshackled-word"."SpeakerTagAudit" WHERE "UserId" = @userId
            """, new { userId }, transaction);
        audit.ShouldBe(["proposal_accepted"]);

        // the tag of the accepted suggestion changed the range: the same base is stale now
        var third = (await Suggest())!;
        await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."SpeakerWordTags" WHERE "LxxRefId" = @Verse""", new { Verse }, transaction);
        (await SpeakerProposalRepository.AcceptAsync(connection, transaction, third.Id, userId, ids, Plan(third.BaseHash), token)).Status
            .ShouldBe(SpeakerDecisionStatus.Stale);
        (await SpeakerProposalRepository.RejectAsync(connection, transaction, third.Id, userId, "no", token)).Proposal!.Reason.ShouldBe("no");
        (await SpeakerProposalRepository.ListAsync(connection, transaction, 0, 500, token)).Items.Count(p => p.UserId == userId).ShouldBe(2);
        (await SpeakerProposalRepository.GetOfUserAsync(connection, transaction, userId, 43, 999, 10, token)).Count.ShouldBe(3);

        // the SQL of the review page runs
        await connection.QueryAsync<OpenSpeakerWordRow>(SpeakerOpenRepository.OpenWords, SpeakerOpenRepository.BookRange(43), transaction);
        await connection.QueryAsync<SpeakerTagCheckRow>(SpeakerOpenRepository.Tags, SpeakerOpenRepository.BookRange(null), transaction);

        await transaction.RollbackAsync(token);

        Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?> Plan(string baseHash) =>
            rows => SpeakerProposalRules.BaseHash(rows) != baseHash ? null : SpeakerTagRules.Set(rows, speakerId);
    }
}
