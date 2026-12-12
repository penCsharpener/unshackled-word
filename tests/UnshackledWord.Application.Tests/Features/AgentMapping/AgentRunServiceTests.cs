using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AgentMapping.Lxx;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Application.Tests.Features.AgentMapping;

public class AgentRunServiceTests
{
    private static StartAgentRunRequest Request(string profile = "p") => new() { Book = AgentRunHarness.Book, FromChapter = 1, FromVerse = 1, ToChapter = 1, ToVerse = 6, Profile = profile };

    [Fact]
    public async Task Estimate_CountsPackagesPrefixAndCaps_WithoutStoringAnything()
    {
        var h = new AgentRunHarness(verses: 6, versesPerPackage: 2, profileSettings: "MaxTokensPerRun=1000");

        var result = await h.Service().EstimateAsync(Request());

        var e = result.Estimate!;
        e.Packages.ShouldBe(3);
        e.Verses.ShouldBe(6);
        e.PrefixTokens.ShouldBe(100);
        e.PromptVersion.ShouldBe("greek-v1");
        e.EstimatedTotalTokens.ShouldBeGreaterThan(1000);
        e.ExceedsCap.ShouldBeTrue();
        e.MaxTokens.ShouldBe(1000);
        e.Warnings.ShouldContain(w => w.Contains("budget-exceeded"));
        h.Builder.Requests.Single().DryRun.ShouldBeTrue();
        h.Builder.Packages.ShouldBeEmpty();
        h.Client.Calls.ShouldBe(0, "an estimate never calls a model");
    }

    [Fact]
    public async Task Estimate_UnknownProfile_IsABadRequest()
    {
        var result = await new AgentRunHarness().Service().EstimateAsync(Request("nope"));

        result.Outcome.ShouldBe(AgentRunPrepareOutcome.BadRequest);
        result.Error.ShouldContain("nope");
    }

    [Fact]
    public async Task Estimate_EmptyRange_IsNotFound()
    {
        var h = new AgentRunHarness(verses: 3);

        var result = await h.Service().EstimateAsync(new AgentRunRangeRequest { Book = AgentRunHarness.Book, FromChapter = 2, FromVerse = 1, Profile = "p" });

        result.Outcome.ShouldBe(AgentRunPrepareOutcome.NotFound);
    }

    [Fact]
    public async Task Start_ByAMaintainerWithoutOwnKey_IsRefused_AndCreatesNoRun()
    {
        var h = new AgentRunHarness(profileSettings: "BaseUrl=https://api.example.com/v1");
        h.Keys.StatusAsync(3, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>()).Returns(AiKeyStatus.Missing);

        var result = await h.Service().CreateRunAsync(Request(), userId: 3);

        result.Outcome.ShouldBe(AgentRunPrepareOutcome.BadRequest);
        result.Error.ShouldContain("Kein eigener Schlüssel");
        await h.Store.DidNotReceive().CreateRunAsync(Arg.Any<AgentRunInsert>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(AiKeyStatus.Ok, AiKeySources.Own)]
    [InlineData(AiKeyStatus.Operator, AiKeySources.Operator)]
    public async Task Start_StoresWhoseKeyTheRunUses(AiKeyStatus status, string source)
    {
        var h = new AgentRunHarness(profileSettings: "BaseUrl=https://api.example.com/v1");
        h.Keys.StatusAsync(3, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>()).Returns(status);
        AgentRunInsert? inserted = null;
        h.Store.CreateRunAsync(Arg.Do<AgentRunInsert>(r => inserted = r), Arg.Any<CancellationToken>()).Returns(11);

        (await h.Service().CreateRunAsync(Request(), userId: 3)).Outcome.ShouldBe(AgentRunPrepareOutcome.Ok);

        inserted!.KeyUserId.ShouldBe(3);
        inserted.KeySource.ShouldBe(source);
    }

    [Fact]
    public async Task Estimate_WithoutOwnKey_IsAWarning_NotAnError()
    {
        var h = new AgentRunHarness();
        h.Keys.StatusAsync(3, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>()).Returns(AiKeyStatus.Missing);

        var result = await h.Service().EstimateAsync(Request(), userId: 3);

        result.Outcome.ShouldBe(AgentRunPrepareOutcome.Ok);
        result.Estimate!.Warnings.ShouldContain(w => w.Contains("Kein eigener Schlüssel"));
    }

    [Fact]
    public async Task Resume_UsesTheResumersKey_AndIsRefusedWithoutOne()
    {
        var h = new AgentRunHarness();
        var runId = h.NewRun();
        var run = h.Runs.Get(runId);
        run.Status = AgentRunStatuses.Failed;
        run.KeyUserId = 3;
        run.KeySource = AiKeySources.Own;
        h.Keys.StatusAsync(4, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>()).Returns(AiKeyStatus.Missing);
        h.Keys.StatusAsync(5, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>()).Returns(AiKeyStatus.Operator);

        (await h.Service().PrepareResumeAsync(new ResumeAgentRunRequest { RunId = runId }, 4, false)).Outcome.ShouldBe(AgentRunPrepareOutcome.BadRequest);
        run.KeyUserId.ShouldBe(3, "a refused resume changes nothing");

        (await h.Service().PrepareResumeAsync(new ResumeAgentRunRequest { RunId = runId }, 5, false)).Outcome.ShouldBe(AgentRunPrepareOutcome.Ok);
        run.KeyUserId.ShouldBe(5);
        run.KeySource.ShouldBe(AiKeySources.Operator);
        run.StatusNote.ShouldBe("Resumed (operator key).");
    }

    [Fact]
    public async Task Resume_ByAnotherMaintainer_RunsOnTheirKey_AndTheNoteNamesThem()
    {
        var h = new AgentRunHarness();
        var runId = h.NewRun();
        var run = h.Runs.Get(runId);
        run.Status = AgentRunStatuses.Failed;
        run.KeyUserId = 3;
        run.KeySource = AiKeySources.Own;
        h.Keys.StatusAsync(6, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>()).Returns(AiKeyStatus.Ok);
        h.Keys.DisplayNameAsync(6, Arg.Any<CancellationToken>()).Returns("Max");

        (await h.Service().PrepareResumeAsync(new ResumeAgentRunRequest { RunId = runId }, 6, false)).Outcome.ShouldBe(AgentRunPrepareOutcome.Ok);

        run.KeyUserId.ShouldBe(6);
        run.KeySource.ShouldBe(AiKeySources.Own);
        run.StatusNote.ShouldBe("Resumed by Max (own key).");
        AgentRunService.ResumeNote(AiKeySources.Operator, "Ada").ShouldBe("Resumed by Ada (operator key).");
    }

    [Fact]
    public async Task Start_CreatesAQueuedRunForTheAiUserOfTheModel_WithCapsAndEstimate()
    {
        var h = new AgentRunHarness(verses: 6, versesPerPackage: 2, profileSettings: "MaxTokensPerRun=100000");
        AgentRunInsert? inserted = null;
        h.Store.CreateRunAsync(Arg.Do<AgentRunInsert>(r => inserted = r), Arg.Any<CancellationToken>()).Returns(11);

        var result = await h.Service().CreateRunAsync(new StartAgentRunRequest { Book = 41, FromChapter = 1, FromVerse = 1, ToVerse = 6, Profile = "p", MaxCostUsd = 3m }, userId: 3);

        result.Outcome.ShouldBe(AgentRunPrepareOutcome.Ok);
        result.RunId.ShouldBe(11);
        inserted!.Status.ShouldBe(AgentRunStatuses.Queued);
        inserted.CreatedByUserId.ShouldBe(3);
        inserted.AiUserId.ShouldBe(7);
        inserted.Profile.ShouldBe("p");
        inserted.Model.ShouldBe("m");
        inserted.PromptVersion.ShouldBe("greek-v1");
        inserted.MaxTokens.ShouldBe((long?)100000);
        inserted.MaxCostUsd.ShouldBe(3m);
        (inserted.EstimatedTokens ?? 0).ShouldBeGreaterThan(0);
        inserted.FromRefId.ShouldBe(AgentRunHarness.RefOf(1));
        inserted.ToRefId.ShouldBe(AgentRunHarness.RefOf(6));
    }

    [Fact]
    public async Task Resume_RequiresAResumableRun_NotActive_AndACapAboveWhatIsSpent()
    {
        var h = new AgentRunHarness();
        var runId = h.NewRun(maxTokens: 500);
        var run = h.Runs.Get(runId);
        run.InputTokens = 400;
        run.OutputTokens = 50;

        (await h.Service().PrepareResumeAsync(new ResumeAgentRunRequest { RunId = runId }, 1, false)).Outcome.ShouldBe(AgentRunPrepareOutcome.Conflict, "a queued run is not resumable");

        run.Status = AgentRunStatuses.BudgetExceeded;
        (await h.Service().PrepareResumeAsync(new ResumeAgentRunRequest { RunId = runId }, 1, activeInProcess: true)).Outcome.ShouldBe(AgentRunPrepareOutcome.Conflict);
        (await h.Service().PrepareResumeAsync(new ResumeAgentRunRequest { RunId = runId, MaxTokens = 450 }, 1, false)).Outcome.ShouldBe(AgentRunPrepareOutcome.BadRequest);
        (await h.Service().PrepareResumeAsync(new ResumeAgentRunRequest { RunId = 99 }, 1, false)).Outcome.ShouldBe(AgentRunPrepareOutcome.NotFound);

        var ok = await h.Service().PrepareResumeAsync(new ResumeAgentRunRequest { RunId = runId, MaxTokens = 9000 }, 1, false);

        ok.Outcome.ShouldBe(AgentRunPrepareOutcome.Ok);
        run.MaxTokens.ShouldBe((long?)9000);
        run.Status.ShouldBe(AgentRunStatuses.Queued);
    }

    [Fact]
    public async Task Cancel_SetsActiveRunsCancelled_AndRefusesFinishedOnes()
    {
        var h = new AgentRunHarness();
        var runId = h.NewRun();
        h.Runs.Get(runId).Status = AgentRunStatuses.Running;

        (await h.Service().CancelAsync(runId)).Outcome.ShouldBe(AgentRunPrepareOutcome.Ok);
        h.Runs.Get(runId).Status.ShouldBe(AgentRunStatuses.Cancelled);
        (await h.Service().CancelAsync(runId)).Outcome.ShouldBe(AgentRunPrepareOutcome.Conflict);
        (await h.Service().CancelAsync(42)).Outcome.ShouldBe(AgentRunPrepareOutcome.NotFound);
    }

    [Fact]
    public async Task ARunThatWasCancelledBeforeItStarted_NeverCallsTheModel()
    {
        var h = new AgentRunHarness();
        var runId = h.NewRun();
        await h.Service().CancelAsync(runId);

        await h.Executor().RunAsync(runId);

        h.Client.Calls.ShouldBe(0);
        h.Runs.Get(runId).Status.ShouldBe(AgentRunStatuses.Cancelled);
    }

    private static AgentRunService LxxService(AgentRunHarness h, out List<AgentBuildRequest> requests)
    {
        var seen = new List<AgentBuildRequest>();
        requests = seen;
        var builder = Substitute.For<IAgentPackageBuilder>();
        builder.BuildAsync(Arg.Do<AgentBuildRequest>(seen.Add), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            var package = new AgentPackageDto { PackageId = Guid.NewGuid().ToString(), Lang = "lxx" };
            package.Verses.Add(new AgentVerseDto { V = "v1", Ref = "Rt 1:1" });
            var response = new GetAgentPackageResponse { Stats = new AgentTokenStats { Verses = 1 } };
            response.Packages.Add(new AgentPackageEnvelope { Package = package, EstimatedTokens = 100, FromRefId = 8001001, ToRefId = 8001001 });
            return Task.FromResult<GetAgentPackageResponse?>(response);
        });

        return new AgentRunService(builder, h.Runs, h.Store, h.Prompts, h.Keys, UnshackledWord.Application.Features.RuntimeSettings.ProfileOnlyAgentRunCaps.Instance, h.Configuration);
    }

    private static StartAgentRunRequest Lxx(Action<StartAgentRunRequest>? configure = null)
    {
        var request = new StartAgentRunRequest { Book = 8, FromChapter = 1, FromVerse = 1, ToVerse = 4, Profile = "p", Mode = "lxx-tag" };
        configure?.Invoke(request);

        return request;
    }

    [Fact]
    public async Task LxxEstimateAndStart_CarryIncludeConfirmedAndTextForm_ToTheBuilderAndTheStoredRun()
    {
        var h = new AgentRunHarness();
        var service = LxxService(h, out var requests);
        AgentRunInsert? inserted = null;
        h.Store.CreateRunAsync(Arg.Do<AgentRunInsert>(r => inserted = r), Arg.Any<CancellationToken>()).Returns(5);

        var estimate = await service.EstimateAsync(Lxx(r => { r.IncludeConfirmed = true; r.TextForm = " TH "; }));
        var created = await service.CreateRunAsync(Lxx(r => { r.IncludeConfirmed = true; r.TextForm = "og"; }), userId: 3);

        estimate.Outcome.ShouldBe(AgentRunPrepareOutcome.Ok);
        created.Outcome.ShouldBe(AgentRunPrepareOutcome.Ok);
        requests.Select(r => (r.IncludeConfirmed, r.TextForm)).ShouldBe([(true, "th"), (true, "og")]);
        inserted!.IncludeConfirmed.ShouldBeTrue();
        inserted.TextForm.ShouldBe("og");
    }

    [Fact]
    public async Task LxxStart_WithoutTheOptions_StoresDefaults()
    {
        var h = new AgentRunHarness();
        var service = LxxService(h, out var requests);
        AgentRunInsert? inserted = null;
        h.Store.CreateRunAsync(Arg.Do<AgentRunInsert>(r => inserted = r), Arg.Any<CancellationToken>()).Returns(5);

        (await service.CreateRunAsync(Lxx(), userId: 3)).Outcome.ShouldBe(AgentRunPrepareOutcome.Ok);

        requests.Single().IncludeConfirmed.ShouldBeFalse();
        requests.Single().TextForm.ShouldBeNull();
        inserted!.IncludeConfirmed.ShouldBeFalse();
        inserted.TextForm.ShouldBeNull();
    }

    [Fact]
    public async Task LxxSkipOpenProposals_GoesToTheBuilder_AndIsStoredInBatchSize_SoTheExecutorSkipsTheSameUnits()
    {
        var h = new AgentRunHarness();
        var service = LxxService(h, out var requests);
        AgentRunInsert? inserted = null;
        h.Store.CreateRunAsync(Arg.Do<AgentRunInsert>(r => inserted = r), Arg.Any<CancellationToken>()).Returns(5);

        (await service.EstimateAsync(Lxx(r => r.SkipOpenProposals = true))).Outcome.ShouldBe(AgentRunPrepareOutcome.Ok);
        (await service.CreateRunAsync(Lxx(r => r.SkipOpenProposals = true), userId: 3)).Outcome.ShouldBe(AgentRunPrepareOutcome.Ok);

        requests.Select(r => r.SkipOpenProposals).ShouldBe([true, true]);
        inserted!.BatchSize.ShouldBe(LxxRunOptions.SkipOpenProposalsMarker);
        LxxRunOptions.SkipsOpenProposals(inserted.Mode, inserted.BatchSize).ShouldBeTrue();
    }

    [Fact]
    public async Task LxxStart_WithoutSkipOpenProposals_StoresNoBatchSize()
    {
        var h = new AgentRunHarness();
        var service = LxxService(h, out var requests);
        AgentRunInsert? inserted = null;
        h.Store.CreateRunAsync(Arg.Do<AgentRunInsert>(r => inserted = r), Arg.Any<CancellationToken>()).Returns(5);

        (await service.CreateRunAsync(Lxx(), userId: 3)).Outcome.ShouldBe(AgentRunPrepareOutcome.Ok);

        requests.Single().SkipOpenProposals.ShouldBeFalse();
        inserted!.BatchSize.ShouldBeNull();
        LxxRunOptions.SkipsOpenProposals(inserted.Mode, inserted.BatchSize).ShouldBeFalse();
        LxxRunOptions.SkipsOpenProposals(AgentModes.FillOpen, LxxRunOptions.SkipOpenProposalsMarker).ShouldBeFalse("other modes use BatchSize as batch size");
    }

    [Fact]
    public async Task SkipOpenProposals_IsABadRequest_ForOtherModes()
    {
        var h = new AgentRunHarness();
        var service = LxxService(h, out var requests);

        var result = await service.EstimateAsync(Lxx(r => { r.SkipOpenProposals = true; r.Mode = "redo"; r.Book = 41; }));

        result.Outcome.ShouldBe(AgentRunPrepareOutcome.BadRequest);
        requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("x", false, "lxx-tag")]
    [InlineData("og", false, "redo")]
    [InlineData(null, true, "fill-open")]
    public async Task TheLxxOptions_AreABadRequest_ForOtherValuesAndOtherModes(string? textForm, bool includeConfirmed, string mode)
    {
        var h = new AgentRunHarness();
        var service = LxxService(h, out var requests);

        var result = await service.EstimateAsync(Lxx(r => { r.TextForm = textForm; r.IncludeConfirmed = includeConfirmed; r.Mode = mode; if (mode != "lxx-tag") { r.Book = 41; } }));

        result.Outcome.ShouldBe(AgentRunPrepareOutcome.BadRequest);
        requests.ShouldBeEmpty();
    }

    private const string OllamaAccountProfile = "Kind=ollama;BaseUrl=https://ollama.com;AllowAccountModels=true";

    private static void AccountModels(AgentRunHarness h, int userId, params string[] tags) =>
        h.Keys.AccountModelsAsync(userId, Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, AiAccountModelList> { ["p"] = new(tags, new DateTime(2026, 11, 29, 9, 0, 0, DateTimeKind.Utc)) });

    [Fact]
    public async Task Start_OnAnAccountModel_RunsOnTheOwnKey_WhenTheKeysAccountListsIt()
    {
        var h = new AgentRunHarness(profileSettings: OllamaAccountProfile);
        h.Keys.StatusAsync(3, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>()).Returns(AiKeyStatus.Ok);
        AccountModels(h, 3, "qwen9:32b");
        AgentRunInsert? inserted = null;
        h.Store.CreateRunAsync(Arg.Do<AgentRunInsert>(r => inserted = r), Arg.Any<CancellationToken>()).Returns(11);

        var request = Request();
        request.Model = "qwen9:32b";
        (await h.Service().CreateRunAsync(request, userId: 3)).Outcome.ShouldBe(AgentRunPrepareOutcome.Ok);

        inserted!.Model.ShouldBe("qwen9:32b");
        inserted.KeySource.ShouldBe(AiKeySources.Own);
    }

    [Theory]
    [InlineData(AiKeyStatus.Operator, OllamaAccountProfile, "qwen9:32b", "nur mit eigenem Schlüssel")]
    [InlineData(AiKeyStatus.Ok, OllamaAccountProfile, "other-model", "Modellliste deines Kontos")]
    [InlineData(AiKeyStatus.Ok, "BaseUrl=https://api.example.com/v1", "qwen9:32b", "nicht kuratiert")]
    public async Task Start_OnAnUncuratedModel_IsRefused_OnTheOperatorKey_WithoutItInTheList_OrWithoutAllowAccountModels(AiKeyStatus status, string settings, string model, string reason)
    {
        var h = new AgentRunHarness(profileSettings: settings);
        h.Keys.StatusAsync(3, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>()).Returns(status);
        AccountModels(h, 3, "qwen9:32b");

        var request = Request();
        request.Model = model;
        var result = await h.Service().CreateRunAsync(request, userId: 3);

        result.Outcome.ShouldBe(AgentRunPrepareOutcome.BadRequest);
        result.Error!.ShouldContain("nicht verfügbar für diesen Schlüssel");
        result.Error.ShouldContain(reason);
        await h.Store.DidNotReceive().CreateRunAsync(Arg.Any<AgentRunInsert>(), Arg.Any<CancellationToken>());

        var estimate = await h.Service().EstimateAsync(request, userId: 3);
        estimate.Outcome.ShouldBe(AgentRunPrepareOutcome.Ok);
        estimate.Estimate!.Warnings.ShouldContain(w => w.Contains("nicht verfügbar"));
    }

    [Fact]
    public async Task Resume_OfAnAccountModelRun_IsRefused_ForAMaintainerWhoseAccountLacksIt()
    {
        var h = new AgentRunHarness(profileSettings: OllamaAccountProfile);
        var runId = h.NewRun();
        var run = h.Runs.Get(runId);
        run.Status = AgentRunStatuses.Failed;
        run.Model = "qwen9:32b";
        run.KeyUserId = 3;
        run.KeySource = AiKeySources.Own;
        h.Keys.StatusAsync(Arg.Any<int>(), Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>()).Returns(AiKeyStatus.Ok);
        AccountModels(h, 4, "gemma4:31b");
        AccountModels(h, 6, "qwen9:32b");

        var refused = await h.Service().PrepareResumeAsync(new ResumeAgentRunRequest { RunId = runId }, 4, false);
        refused.Outcome.ShouldBe(AgentRunPrepareOutcome.BadRequest);
        refused.Error!.ShouldContain("Modell qwen9:32b nicht verfügbar");
        run.KeyUserId.ShouldBe(3, "a refused resume changes nothing");

        (await h.Service().PrepareResumeAsync(new ResumeAgentRunRequest { RunId = runId }, 6, false)).Outcome.ShouldBe(AgentRunPrepareOutcome.Ok);
        run.KeyUserId.ShouldBe(6);
    }
}
