using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Speakers;

namespace UnshackledWord.Application.Tests.Features.Speakers;

/// <summary>Roadmap 0041.7: nothing-to-change, withdrawal, stale of the range only, snapshot, open passages and stale tags.</summary>
public class SpeakerProposalServiceTests
{
    private readonly ISpeakerProposalRepository _repository = Substitute.For<ISpeakerProposalRepository>();
    private readonly ISpeakerTagRepository _tags = Substitute.For<ISpeakerTagRepository>();
    private readonly ISpeakerChapterRepository _words = Substitute.For<ISpeakerChapterRepository>();
    private readonly IVerseMappingRepository _originals = Substitute.For<IVerseMappingRepository>();
    private readonly ISpeakerChapterReadService _reader = Substitute.For<ISpeakerChapterReadService>();
    private readonly IAdminLogRepository _adminLog = Substitute.For<IAdminLogRepository>();

    private readonly List<SpeakerStepValueRow> _rows =
    [
        new() { StepWordId = 1, LxxRefId = 43003016, Position = 1, Text = "α", SpeakerId = 1, Origin = "span" },
        new() { StepWordId = 2, LxxRefId = 43003016, Position = 2, Text = "β", SpeakerId = 1, Origin = "span" },
        new() { StepWordId = 3, LxxRefId = 43003017, Position = 1, Text = "γ", SpeakerId = 1, Origin = "span" },
    ];

    private SpeakerProposalDraft? _draft;
    private SpeakerProposalPlan? _plan;

    private SpeakerProposalService Service(bool pendingOfRange = false)
    {
        _originals.GetChapterOriginalWordsAsync(false, 43, 3, Arg.Any<CancellationToken>())
            .Returns(_rows.Select(r => new ChapterOriginalWordRow { Id = r.StepWordId, HebRefId = r.LxxRefId, Position = r.Position }).ToList());
        _words.GetStepValuesAsync(false, Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns(call => _rows.Where(r => call.Arg<IReadOnlyCollection<int>>().Contains(r.StepWordId)).ToList());
        _repository.ProposeAsync(Arg.Any<SpeakerProposalTarget>(), Arg.Any<IReadOnlyCollection<int>>(),
                Arg.Any<Func<IReadOnlyList<SpeakerStepValueRow>, SpeakerProposalPlan>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _plan = call.Arg<Func<IReadOnlyList<SpeakerStepValueRow>, SpeakerProposalPlan>>()(_rows);
                _draft = _plan.Draft;
                var target = call.Arg<SpeakerProposalTarget>();
                return _plan.Stale || (_plan.Draft is null && !pendingOfRange) ? null : Record(target.First, target.Last, _draft);
            });
        return new SpeakerProposalService(_repository, _tags, _words, _originals, _reader, _adminLog);
    }

    private static SpeakerProposalRecord Record(SpeakerWordRef first, SpeakerWordRef last, SpeakerProposalDraft? draft) =>
        new(1, 43, 3, first, last, draft?.Reset ?? false, draft?.SpeakerId, draft?.BaseHash ?? "", draft?.Words
            ?? [new SpeakerProposalWord(first.LxxRefId, first.Position, 0, 16, 0, null, null)], 5, DateTimeOffset.UnixEpoch, "pending", null, null);

    private static SaveSpeakerTagsRequest Narrator() => new()
    {
        BibleBookId = 43, Chapter = 3, Narrator = true,
        From = new SpeakerWordAddress { Verse = 16, Position = 1 }, To = new SpeakerWordAddress { Verse = 16, Position = 2 },
    };

    [Fact]
    public async Task A_suggestion_stores_the_speakers_before_and_after()
    {
        var outcome = await Service().SuggestSaveAsync(5, Narrator(), TestContext.Current.CancellationToken);

        outcome.Status.ShouldBe(SpeakerProposalStatus.Proposed);
        _draft!.Words.Select(w => (w.Verse, w.Position, w.Before?.SpeakerId, After: w.After?.SpeakerId)).ShouldBe([(16, 1, 1, null), (16, 2, 1, null)]);
        outcome.Proposal!.Narrator.ShouldBeTrue();
        (outcome.Proposal.From.Position, outcome.Proposal.To.Position).ShouldBe((1, 2));
    }

    [Theory]
    [InlineData(false, SpeakerProposalStatus.BadRequest)]
    [InlineData(true, SpeakerProposalStatus.Withdrawn)]
    public async Task A_suggestion_that_changes_nothing_is_refused_or_withdraws_the_own_pending_one(bool pending, SpeakerProposalStatus expected)
    {
        var outcome = await Service(pending).SuggestResetAsync(5, new ResetSpeakerTagsRequest
        {
            BibleBookId = 43, Chapter = 3, From = new SpeakerWordAddress { Verse = 16, Position = 1 }, To = new SpeakerWordAddress { Verse = 17, Position = 1 },
        }, TestContext.Current.CancellationToken);

        outcome.Status.ShouldBe(expected);
    }

    [Fact]
    public async Task Accepting_is_stale_by_the_words_of_the_range_only()
    {
        var token = TestContext.Current.CancellationToken;
        var service = Service();
        await service.SuggestSaveAsync(5, Narrator(), token);
        var record = Record(new SpeakerWordRef(43003016, 1, 0), new SpeakerWordRef(43003016, 2, 0), _draft);
        _repository.GetAsync(1, Arg.Any<CancellationToken>()).Returns(record);
        IReadOnlyList<SpeakerTagChange>? changes = null;
        _repository.AcceptAsync(1, 9, Arg.Any<IReadOnlyCollection<int>>(),
                Arg.Any<Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                changes = call.Arg<Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?>>()(_rows);
                return new SpeakerProposalDecision(changes is null ? SpeakerDecisionStatus.Stale : SpeakerDecisionStatus.Ok, record);
            });

        // a tag outside the range does not matter
        _rows[2] = _rows[2] with { HasTag = true, TagWordHash = "x" };
        (await service.AcceptAsync(9, 1, token)).Status.ShouldBe(SpeakerProposalStatus.Ok);
        changes!.Count.ShouldBe(2);
        await _adminLog.Received(1).AppendAsync(Arg.Is<AdminLogEntry>(e => e.Action == "speaker_proposal_accepted" && e.TargetUserId == 5), null,
            Arg.Any<CancellationToken>());

        foreach (var changed in new[]
                 {
                     _rows[1] with { SpeakerId = 2 }, _rows[1] with { Text = "δ" }, _rows[1] with { HasTag = true, TagWordHash = "x" },
                 })
        {
            var before = _rows[1];
            _rows[1] = changed;
            (await service.AcceptAsync(9, 1, token)).Status.ShouldBe(SpeakerProposalStatus.Stale);
            _rows[1] = before;
        }
    }

    [Fact]
    public async Task Accepting_a_reset_suggestion_removes_the_own_tags_of_the_range()
    {
        var token = TestContext.Current.CancellationToken;
        var service = Service();
        _rows[0] = _rows[0] with { HasTag = true, TagSpeakerId = 2, TagWordHash = UnshackledWord.Application.Features.Seed.Anchoring.SourceKey.Hash("α") };

        var suggested = await service.SuggestResetAsync(5, new ResetSpeakerTagsRequest
        {
            BibleBookId = 43, Chapter = 3, TagVersion = SpeakerTagRules.Version(_rows),
            From = new SpeakerWordAddress { Verse = 16, Position = 1 }, To = new SpeakerWordAddress { Verse = 16, Position = 2 },
        }, token);

        suggested.Status.ShouldBe(SpeakerProposalStatus.Proposed);
        suggested.Proposal!.Reset.ShouldBeTrue();
        suggested.Proposal.Narrator.ShouldBeFalse();
        var record = Record(new SpeakerWordRef(43003016, 1, 0), new SpeakerWordRef(43003016, 2, 0), _draft);
        _repository.GetAsync(1, Arg.Any<CancellationToken>()).Returns(record);
        IReadOnlyList<SpeakerTagChange>? changes = null;
        _repository.AcceptAsync(1, 9, Arg.Any<IReadOnlyCollection<int>>(),
                Arg.Any<Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                changes = call.Arg<Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?>>()(_rows);
                return new SpeakerProposalDecision(SpeakerDecisionStatus.Ok, record);
            });

        (await service.AcceptAsync(9, 1, token)).Status.ShouldBe(SpeakerProposalStatus.Ok);

        changes.ShouldBe(SpeakerTagRules.Reset(_rows.Take(2)));
        changes!.Single().StepWordId.ShouldBe(1);
    }

    [Fact]
    public void Open_words_join_to_passages_and_only_changed_or_missing_words_make_a_tag_stale()
    {
        var passages = SpeakerOpenService.Passages(
        [
            new OpenSpeakerWordRow { BibleBookId = 43, HebRefId = 43003001, AltSpeakerIds = [1, 2] },
            new OpenSpeakerWordRow { BibleBookId = 43, HebRefId = 43003001 },
            new OpenSpeakerWordRow { BibleBookId = 43, HebRefId = 43003002, AltSpeakerIds = [2, 3] },
            new OpenSpeakerWordRow { BibleBookId = 43, HebRefId = 43003005 },
            new OpenSpeakerWordRow { BibleBookId = 43, HebRefId = 43004006 },
        ]);
        passages.Select(p => (p.Chapter, p.FromVerse, p.ToVerse, p.Words)).ShouldBe([(3, 1, 2, 3), (3, 5, 5, 1), (4, 6, 6, 1)]);
        passages[0].Candidates.ShouldBe([1, 2, 3]);

        var hash = UnshackledWord.Application.Features.Seed.Anchoring.SourceKey.Hash("α");
        SpeakerOpenService.Stale(
            [
                new SpeakerTagCheckRow { HebRefId = 43003001, Position = 1, WordHash = hash, Text = "α" },
                new SpeakerTagCheckRow { HebRefId = 43003001, Position = 2, WordHash = hash, Text = "β" },
                new SpeakerTagCheckRow { HebRefId = 43003001, Position = 3, WordHash = hash },
            ])
            .Select(s => (s.Position, s.Problem)).ShouldBe([(2, "changed"), (3, "gone")]);
    }
}
