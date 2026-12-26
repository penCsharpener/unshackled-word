using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Features.Speakers.AiRun;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Infrastructure.Repositories;
using UnshackledWord.Infrastructure.Services;
using UnshackledWord.Infrastructure.Speakers;
using UnshackledWord.Infrastructure.Speakers.AiRun;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>Roadmap 0041.8c: the decisions on the items of a run over the gaps of Matthew.</summary>
public partial class SpeakerRunDatabaseTests
{
    private sealed record Review(Setup Setup, int RunId, SpeakerReviewService Service, SpeakerTagService Tags, SpeakerProposalService Suggestions,
        SpeakerChapterReadService Reader);

    private async Task<Review> ReviewAsync()
    {
        var setup = Build();
        var runId = await StartAsync(setup, Request());
        await setup.Executor.RunAsync(runId, TestContext.Current.CancellationToken);

        var factory = setup.Factory;
        var words = new SpeakerChapterRepository(factory);
        var originals = new VerseMappingRepository(new DbReader(factory, NullLogger<DbReader>.Instance), factory);
        var tags = new SpeakerTagRepository(factory);
        var reader = new SpeakerChapterReadService(words, originals);

        return new Review(setup, runId,
            new SpeakerReviewService(new SpeakerReviewRepository(factory), tags, words, new SpeakerRunDataRepository(factory), originals, reader),
            new SpeakerTagService(tags, words, originals, reader),
            new SpeakerProposalService(new SpeakerProposalRepository(factory), tags, words, originals, reader, Substitute.For<IAdminLogRepository>()),
            reader);
    }

    private static async Task<SpeakerRunProposalListResponse> ItemsAsync(Review review, string state = "pending") =>
        await review.Service.ListAsync(new ListSpeakerRunProposalsRequest { State = state, PageSize = 50 }, TestContext.Current.CancellationToken);

    private async Task<string> DecideAsync(Review review, int id, string action, int? speakerId = null, bool narrator = false) =>
        (await review.Service.DecideAsync(_userId,
            new DecideSpeakerRunProposalsRequest { Ids = [id], Action = action, SpeakerId = speakerId, Narrator = narrator },
            TestContext.Current.CancellationToken))!.Results.Single().Status;

    /// <summary>Confirmed and proposed rows of the words of an item.</summary>
    private async Task<List<(string Status, string Source, int? RunId, int? SpeakerId, int? UserId)>> RowsAsync(int itemId)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        return (await connection.QueryAsync<(string, string, int?, int?, int?)>("""
            SELECT t."Status", t."Source", t."AgentRunId", t."SpeakerId", t."UpdatedByUserId"
            FROM "unshackled-word"."SpeakerRunItems" i
                CROSS JOIN jsonb_to_recordset(i."Words") w("lxxRefId" int4, "position" int4, "occurrence" int2)
                JOIN "unshackled-word"."SpeakerWordTags" t
                    ON t."LxxRefId" = w."lxxRefId" AND t."Position" = w."position" AND t."Occurrence" = w."occurrence"
            WHERE i."Id" = @itemId
            """, new { itemId })).AsList();
    }

    private Task<int> AuditRowsAsync() => ScalarAsync<int>($"""SELECT count(*)::int4 FROM "unshackled-word"."SpeakerTagAudit" WHERE "UserId" = {_userId}""");

    private static SaveSpeakerTagsRequest Save(SpeakerRunProposalResponse item, string? tagVersion) => new()
    {
        BibleBookId = item.BibleBookId, Chapter = item.Chapter, TagVersion = tagVersion, Narrator = true, Level = 200,
        From = new SpeakerWordAddress { Verse = item.Words[0].Verse, Position = item.Words[0].Position, Occurrence = item.Words[0].Occurrence },
        To = new SpeakerWordAddress { Verse = item.Words[^1].Verse, Position = item.Words[^1].Position, Occurrence = item.Words[^1].Occurrence },
    };

    private async Task<string?> VersionAsync(Review review, SpeakerRunProposalResponse item) =>
        (await review.Reader.GetChapterAsync(item.BibleBookId, item.Chapter, 200, token: TestContext.Current.CancellationToken))!.TagVersion;

    [Fact]
    public async Task Accept_writes_ai_tags_with_the_run_change_writes_human_ones_and_reject_removes_the_proposal()
    {
        var review = await ReviewAsync();
        var token = TestContext.Current.CancellationToken;
        var open = new SpeakerOpenRepository(review.Setup.Factory);
        var openBefore = (await open.GetOpenWordsAsync(40, token)).Count;
        var list = await ItemsAsync(review);
        var items = list.Proposals;
        (list.Total, list.Pending).ShouldBe((items.Count, items.Count));
        items.ShouldAllBe(i => !i.Stale && i.State == "pending" && i.RunId == review.RunId && i.Model == Model);

        (await VersionAsync(review, items[0])).ShouldBeNull();
        var preview = (await review.Service.PreviewAsync(items[0].Id, 200, token)).Preview!;
        preview.After.TagVersion.ShouldBe(preview.Before.TagVersion);
        (await RowsAsync(items[0].Id)).ShouldAllBe(r => r.Status == "proposed");

        (await DecideAsync(review, items[0].Id, "accept")).ShouldBe("ok");

        var accepted = await RowsAsync(items[0].Id);
        accepted.Count.ShouldBe(items[0].Words.Count);
        accepted.ShouldAllBe(r => r.Status == "confirmed" && r.Source == "ai" && r.RunId == review.RunId && r.SpeakerId == items[0].SpeakerId
                                  && r.UserId == _userId);
        (await VersionAsync(review, items[0])).ShouldNotBeNull();
        (await open.GetOpenWordsAsync(40, token)).Count.ShouldBeLessThan(openBefore);
        (await AuditRowsAsync()).ShouldBe(1);
        (await DecideAsync(review, items[0].Id, "reject")).ShouldBe("notPending");

        (await DecideAsync(review, items[1].Id, "change", items[0].SpeakerId)).ShouldBe("ok");
        (await DecideAsync(review, items[2].Id, "change", narrator: true)).ShouldBe("ok");
        (await RowsAsync(items[1].Id)).ShouldAllBe(r => r.Status == "confirmed" && r.Source == "human" && r.RunId == null && r.SpeakerId == items[0].SpeakerId);
        (await RowsAsync(items[2].Id)).ShouldAllBe(r => r.Status == "confirmed" && r.Source == "human" && r.RunId == null && r.SpeakerId == null);
        (await AuditRowsAsync()).ShouldBe(3);

        (await DecideAsync(review, items[3].Id, "reject")).ShouldBe("ok");
        (await RowsAsync(items[3].Id)).ShouldBeEmpty();
        (await AuditRowsAsync()).ShouldBe(3);

        var counts = (await review.Setup.Service.GetReportAsync(review.RunId, token))!.Review;
        (counts.Accepted, counts.Changed, counts.Rejected, counts.Pending).ShouldBe((1, 2, 1, items.Count - 4));
        var decided = await ItemsAsync(review, "decided");
        decided.Proposals.Select(p => p.Id).ShouldBe([items[3].Id, items[2].Id, items[1].Id, items[0].Id]);
        (decided.Proposals[2].FinalSpeakerId, decided.Proposals[1].FinalSpeakerId).ShouldBe((items[0].SpeakerId, null));
        decided.Proposals.ShouldAllBe(p => p.DecidedByDisplayName == "speaker-run-db" && p.DecidedAt != null);
    }

    [Fact]
    public async Task An_edit_makes_the_item_stale_and_a_batch_decides_the_others()
    {
        var review = await ReviewAsync();
        var token = TestContext.Current.CancellationToken;
        var items = (await ItemsAsync(review)).Proposals;

        // the editor, then an accepted suggestion of a user
        (await review.Tags.SaveAsync(_userId, Save(items[0], null), token)).Status.ShouldBe(SpeakerTagStatus.Ok);
        var suggested = await review.Suggestions.SuggestSaveAsync(_userId, Save(items[1], await VersionAsync(review, items[1])), token);
        suggested.Status.ShouldBe(SpeakerProposalStatus.Proposed, suggested.Message);
        (await review.Suggestions.AcceptAsync(_userId, suggested.Proposal!.Id, token)).Status.ShouldBe(SpeakerProposalStatus.Ok);

        var listed = (await ItemsAsync(review)).Proposals;
        listed.Where(p => p.Stale).Select(p => p.Id).ShouldBe([items[0].Id, items[1].Id]);
        var rows = await RowsAsync(items[0].Id);
        var audit = await AuditRowsAsync();

        (await DecideAsync(review, items[0].Id, "accept")).ShouldBe("stale");
        (await DecideAsync(review, items[0].Id, "change", items[0].SpeakerId)).ShouldBe("stale");

        (await RowsAsync(items[0].Id)).ShouldBe(rows, ignoreOrder: true);
        (await AuditRowsAsync()).ShouldBe(audit);

        var response = (await review.Service.DecideAsync(_userId,
            new DecideSpeakerRunProposalsRequest { Ids = [items[2].Id, items[0].Id, int.MaxValue, items[3].Id], Action = "accept" }, token))!;
        response.Results.Select(r => r.Status).ShouldBe(["ok", "stale", "notFound", "ok"]);
        response.Pending.ShouldBe(items.Count - 2);

        (await DecideAsync(review, items[0].Id, "reject")).ShouldBe("ok");
        (await RowsAsync(items[0].Id)).ShouldAllBe(r => r.Status == "confirmed" && r.Source == "human");
        (await DecideAsync(review, items[1].Id, "reject")).ShouldBe("ok");
        (await review.Service.DecideAsync(_userId,
            new DecideSpeakerRunProposalsRequest { Ids = [items[4].Id], Action = "change", SpeakerId = int.MaxValue }, token)).ShouldBeNull();
    }

    [Fact]
    public async Task Parallel_decisions_and_an_overlapping_editor_save_decide_each_item_once()
    {
        var review = await ReviewAsync();
        var token = TestContext.Current.CancellationToken;
        var items = (await ItemsAsync(review)).Proposals;

        foreach (var item in items.Take(4))
        {
            var audit = await AuditRowsAsync();
            var statuses = await Task.WhenAll(Task.Run(() => DecideAsync(review, item.Id, "accept"), token),
                Task.Run(() => DecideAsync(review, item.Id, "accept"), token), Task.Run(() => DecideAsync(review, item.Id, "reject"), token));
            statuses.Count(s => s == "ok").ShouldBe(1);
            statuses.Count(s => s == "notPending").ShouldBe(2);
            (await AuditRowsAsync()).ShouldBeInRange(audit, audit + 1);
            (await RowsAsync(item.Id)).ShouldAllBe(r => r.Status == "confirmed");
        }

        foreach (var item in items.Skip(4).Take(6))
        {
            var version = await VersionAsync(review, item);
            var accept = Task.Run(() => DecideAsync(review, item.Id, "accept"), token);
            var save = Task.Run(() => review.Tags.SaveAsync(_userId, Save(item, version), token), token);
            await Task.WhenAll(accept, save);

            var rows = (await RowsAsync(item.Id)).Where(r => r.Status == "confirmed").ToList();
            if (await accept == "ok")
            {
                (await save).Status.ShouldBe(SpeakerTagStatus.Stale);
                rows.ShouldAllBe(r => r.Source == "ai");
            }
            else
            {
                ((await accept), (await save).Status).ShouldBe(("stale", SpeakerTagStatus.Ok));
                rows.ShouldAllBe(r => r.Source == "human");
            }
        }
    }
}
