using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Application.Tests.Features.AgentMapping;

public class AgentRunExecutorTests
{
    [Fact]
    public async Task AllPackagesAreSent_ProposalsStored_AndUsageSummedPerPackageAndRun()
    {
        var h = new AgentRunHarness(verses: 6, versesPerPackage: 2);
        var runId = h.NewRun();

        await h.Executor().RunAsync(runId);

        var run = h.Runs.Get(runId);
        run.Status.ShouldBe(AgentRunStatuses.Completed);
        h.Client.Calls.ShouldBe(3);
        h.Proposals.Proposed.Distinct().Count().ShouldBe(6);
        run.InputTokens.ShouldBe(900);
        run.CachedInputTokens.ShouldBe(300);
        run.OutputTokens.ShouldBe(150);
        h.Runs.Usage.Select(u => u.PackageId).Distinct().Count().ShouldBe(3, "tokens are stored per package");
        h.Client.Requests.ShouldAllBe(r => r.StaticPrefix.Length == 400, "the static prefix is the same for every package");
        h.Builder.Requests[0].ExistingRunId.ShouldBe(runId, "packages belong to the run, no new run is created");
    }

    [Fact]
    public async Task RunWithoutAResolvableKey_FailsWithTheResolverNote_AndNeverCallsTheModel()
    {
        var h = new AgentRunHarness();
        var runId = h.NewRun();
        h.Runs.Get(runId).KeyUserId = 4;
        h.Runs.Get(runId).KeySource = AiKeySources.Operator;
        h.Keys.ResolveAsync(4, AiKeySources.Operator, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>()).Returns(AiKeyResolution.Fail("Betreiberschlüssel nur für Admins."));

        await h.Executor().RunAsync(runId);

        var run = h.Runs.Get(runId);
        run.Status.ShouldBe(AgentRunStatuses.Failed);
        run.StatusNote.ShouldBe("Betreiberschlüssel nur für Admins.");
        h.Client.Calls.ShouldBe(0);
        h.Clients.DidNotReceive().Create(Arg.Any<AgentProfile>(), Arg.Any<AiCredential>());
    }

    [Fact]
    public async Task TheResolvedCredential_IsHandedToTheClientFactory()
    {
        var h = new AgentRunHarness();
        var runId = h.NewRun();
        h.Runs.Get(runId).KeyUserId = 3;
        h.Runs.Get(runId).KeySource = AiKeySources.Own;
        var credential = AiCredential.Own(AiSecret.From("own-key-of-user-3-abcdef"), 3, 9, DateTime.UtcNow);
        h.Keys.ResolveAsync(3, AiKeySources.Own, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>()).Returns(new AiKeyResolution(credential, null));

        await h.Executor().RunAsync(runId);

        h.Clients.Received(1).Create(Arg.Is<AgentProfile>(p => p.Name == "p"), credential);
        h.Runs.Get(runId).Status.ShouldBe(AgentRunStatuses.Completed);
    }

    [Fact]
    public async Task RejectedVerse_IsResubmittedOnce_WithTheValidatorMessagesAppended()
    {
        var h = new AgentRunHarness(verses: 2, versesPerPackage: 2);
        h.Proposals.Rejects = (refId, attempt) => refId == AgentRunHarness.RefOf(2) && attempt == 1;
        var runId = h.NewRun();

        await h.Executor().RunAsync(runId);

        h.Client.Calls.ShouldBe(2);
        var retry = h.Client.Requests.Last();
        retry.Turns.Count.ShouldBe(2);
        retry.Turns[0].Role.ShouldBe(AgentModelTurn.Assistant);
        retry.Turns[1].Role.ShouldBe(AgentModelTurn.User);
        retry.Turns[1].Text.ShouldContain("v2 g1: source s9 belongs to another verse");
        h.Proposals.Proposed.Distinct().Count().ShouldBe(2);
        h.Runs.Get(runId).Status.ShouldBe(AgentRunStatuses.Completed);
    }

    [Fact]
    public async Task ResubmissionStopsAfterTwoRetries()
    {
        var h = new AgentRunHarness(verses: 1, versesPerPackage: 1);
        h.Proposals.Rejects = (_, _) => true;
        var runId = h.NewRun();

        await h.Executor().RunAsync(runId);

        h.Client.Calls.ShouldBe(1 + AgentRunExecutor.MaxResubmissions);
        h.Proposals.Proposed.ShouldBeEmpty();
        h.Runs.Get(runId).StatusNote.ShouldContain("problem(s) left");
    }

    [Fact]
    public async Task OnlyTheRejectedVersesAreAskedAgain()
    {
        var h = new AgentRunHarness(verses: 2, versesPerPackage: 2);
        h.Proposals.Rejects = (refId, attempt) => refId == AgentRunHarness.RefOf(1) && attempt == 1;
        h.Client.Script = (request, number) => Task.FromResult(number == 1 ? h.Client.Answer(request) : h.Client.Answer(request, ["v1"]));
        var runId = h.NewRun();

        await h.Executor().RunAsync(runId);

        h.Proposals.Attempts[AgentRunHarness.RefOf(2)].ShouldBe(1, "the accepted verse is not sent a second time");
        h.Proposals.Attempts[AgentRunHarness.RefOf(1)].ShouldBe(2);
    }

    [Fact]
    public async Task BudgetCap_StopsBeforeThePackageThatWouldPassIt_AndResumeContinuesWithoutRedoingStoredVerses()
    {
        var h = new AgentRunHarness(verses: 6, versesPerPackage: 2);
        var runId = h.NewRun(maxTokens: 500); // prefix 100 + package 200 + answer 60 = 360 per package; 350 are spent after the first call

        await h.Executor().RunAsync(runId);

        var run = h.Runs.Get(runId);
        run.Status.ShouldBe(AgentRunStatuses.BudgetExceeded);
        h.Client.Calls.ShouldBe(1, "the second package was not sent");
        h.Proposals.Proposed.Distinct().Count().ShouldBe(2);
        run.StatusNote.ShouldContain("MaxTokens 500");

        var prepared = await h.Service().PrepareResumeAsync(new ResumeAgentRunRequest { RunId = runId, MaxTokens = 5000 }, 1, activeInProcess: false);
        prepared.Outcome.ShouldBe(AgentRunPrepareOutcome.Ok);
        run.Status.ShouldBe(AgentRunStatuses.Queued);

        await h.Executor().RunAsync(runId);

        run.Status.ShouldBe(AgentRunStatuses.Completed);
        h.Client.Calls.ShouldBe(3);
        h.Proposals.Proposed.Distinct().Count().ShouldBe(6);
        h.Proposals.Attempts[AgentRunHarness.RefOf(1)].ShouldBe(1, "verses stored before the stop are not asked again");
        h.Builder.Requests.Last().SkipRefIds!.ShouldContain(AgentRunHarness.RefOf(1));
    }

    [Fact]
    public async Task CostCap_StopsTheRunToo()
    {
        var h = new AgentRunHarness(verses: 4, versesPerPackage: 2, profileSettings: "Models:m:Tag=m;Models:m:InputPricePerMillion=1000;Models:m:OutputPricePerMillion=1000");
        var runId = h.NewRun(maxCost: 0.5m); // 350 tokens * 1000 / 1M = 0.35 USD after the first call; the next package estimate is 0.36

        await h.Executor().RunAsync(runId);

        h.Runs.Get(runId).Status.ShouldBe(AgentRunStatuses.BudgetExceeded);
        h.Runs.Get(runId).CostUsd.ShouldBe(0.35m);
        h.Client.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task Cancel_StopsAfterThePackageInFlight_AndKeepsTheCancelledStatus()
    {
        var h = new AgentRunHarness(verses: 6, versesPerPackage: 2);
        var runId = h.NewRun();
        h.Client.Script = async (request, number) =>
        {
            if (number == 1)
            {
                await h.Runs.SetRunStatusAsync(runId, AgentRunStatuses.Cancelled, "Cancelled by the maintainer"); // the maintainer cancels during the first call
            }

            return h.Client.Answer(request);
        };

        await h.Executor().RunAsync(runId);

        h.Client.Calls.ShouldBe(1);
        h.Proposals.Proposed.Distinct().Count().ShouldBe(2, "the package in flight finished and was stored");
        h.Runs.Get(runId).Status.ShouldBe(AgentRunStatuses.Cancelled);
    }

    [Fact]
    public async Task SchemaFailure_ShrinksThePackageAndTheRestOfTheRun()
    {
        var h = new AgentRunHarness(verses: 8, versesPerPackage: 4);
        h.Client.Script = (request, _) =>
        {
            var count = System.Text.Json.JsonDocument.Parse(request.PackageJson).RootElement.GetProperty("verses").GetArrayLength();
            if (count > 2)
            {
                throw new AgentModelException(AgentModelErrorKind.SchemaFailure, "cut off", outputTokens: 1000, inputTokens: 200);
            }

            return Task.FromResult(h.Client.Answer(request));
        };
        var runId = h.NewRun();

        await h.Executor().RunAsync(runId);

        var run = h.Runs.Get(runId);
        run.Status.ShouldBe(AgentRunStatuses.Completed);
        h.Proposals.Proposed.Distinct().Count().ShouldBe(8);
        h.Client.Requests.Count(r => System.Text.Json.JsonDocument.Parse(r.PackageJson).RootElement.GetProperty("verses").GetArrayLength() > 2).ShouldBe(1,
            "one failure, then every package (also the ones built before) is cut to at most 2 verses");
        h.Builder.Requests.Any(r => r.MaxVersesPerPackage == 2 && r.ExistingRunId == runId).ShouldBeTrue();
        run.OutputTokens.ShouldBeGreaterThanOrEqualTo(1000, "the cut-off answer is billed and stored");
    }

    [Fact]
    public async Task SchemaFailureOnASingleVerse_FailsThatPackageOnly()
    {
        var h = new AgentRunHarness(verses: 2, versesPerPackage: 1);
        h.Client.Script = (request, number) => number == 1
            ? throw new AgentModelException(AgentModelErrorKind.SchemaFailure, "not json")
            : Task.FromResult(h.Client.Answer(request));
        var runId = h.NewRun();

        await h.Executor().RunAsync(runId);

        h.Runs.Get(runId).Status.ShouldBe(AgentRunStatuses.Completed);
        h.Runs.Get(runId).StatusNote.ShouldContain("1 package(s) failed");
        h.Proposals.Proposed.Distinct().Count().ShouldBe(1);
        await h.Store.Received(1).SetPackageStatusAsync(Arg.Any<Guid>(), AgentPackageStatuses.Failed, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProviderRejectsTheKey_FailsTheRunAtOnce_WithoutRetry_AndMarksTheKeyRejected()
    {
        var h = new AgentRunHarness(verses: 4, versesPerPackage: 2);
        var credential = OwnKey(h, h.NewRun(), out var runId);
        h.Client.Script = (_, _) => throw new AgentModelException(AgentModelErrorKind.Auth, "HTTP 401: bad key", statusCode: 401);

        await h.Executor().RunAsync(runId);

        h.Client.Calls.ShouldBe(1, "a rejected key is never retried");
        h.Runs.Get(runId).Status.ShouldBe(AgentRunStatuses.Failed);
        h.Runs.Get(runId).StatusNote.ShouldContain("vom Anbieter abgelehnt (HTTP 401)");
        await h.Keys.Received(1).RejectedAsync(credential, Arg.Is<AgentProfile>(p => p.Name == "p"), 401, Arg.Any<CancellationToken>());
        await h.Keys.DidNotReceive().MarkUsedAsync(Arg.Any<AiCredential>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task KeyRemovedMidRun_StopsBeforeTheNextPackage_AsAResumableFailure()
    {
        var h = new AgentRunHarness(verses: 6, versesPerPackage: 2);
        var credential = OwnKey(h, h.NewRun(), out var runId);
        h.Keys.StillValidAsync(credential, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>())
            .Returns(AiKeyValidity.Valid, AiKeyValidity.Invalid("Schlüssel entfernt: Max hat keinen API-Schlüssel mehr für Profil p."));

        await h.Executor().RunAsync(runId);

        var run = h.Runs.Get(runId);
        h.Client.Calls.ShouldBe(1, "the first package was sent, the check before the second one stopped the run");
        h.Proposals.Proposed.Distinct().Count().ShouldBe(2, "the package in flight finished and was stored");
        run.Status.ShouldBe(AgentRunStatuses.Failed);
        AgentRunStatuses.CanResume(run.Status).ShouldBeTrue();
        run.StatusNote.ShouldStartWith("Schlüssel entfernt");
        await h.Store.Received().SetPackageStatusAsync(Arg.Any<Guid>(), AgentPackageStatuses.Expired, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UserDeactivatedOrRoleRevokedMidRun_StopsLikeARemovedKey()
    {
        // Deactivation and the loss of the last write role delete the user's keys (0032.4): the next check sees no row.
        var h = new AgentRunHarness(verses: 4, versesPerPackage: 1);
        var credential = OwnKey(h, h.NewRun(), out var runId);
        h.Keys.StillValidAsync(credential, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>())
            .Returns(AiKeyValidity.Valid, AiKeyValidity.Valid, AiKeyValidity.Invalid("Schlüssel entfernt"));

        await h.Executor().RunAsync(runId);

        h.Client.Calls.ShouldBe(2);
        h.Runs.Get(runId).Status.ShouldBe(AgentRunStatuses.Failed);
    }

    [Fact]
    public async Task KeyReplacedMidRun_IsResolvedAgain_AndTheRunGoesOnWithTheNewKey()
    {
        var h = new AgentRunHarness(verses: 6, versesPerPackage: 2);
        var runId = h.NewRun();
        h.Runs.Get(runId).KeyUserId = 3;
        h.Runs.Get(runId).KeySource = AiKeySources.Own;
        var first = AiCredential.Own(AiSecret.From("first-key-of-user-3-abcdef"), 3, 9, new DateTime(2026, 11, 29, 8, 0, 0, DateTimeKind.Utc));
        var second = AiCredential.Own(AiSecret.From("second-key-of-user-3-ghijk"), 3, 9, new DateTime(2026, 11, 29, 9, 0, 0, DateTimeKind.Utc));
        h.Keys.ResolveAsync(3, AiKeySources.Own, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>())
            .Returns(new AiKeyResolution(first, null), new AiKeyResolution(second, null));
        h.Keys.StillValidAsync(first, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>()).Returns(AiKeyValidity.Valid, AiKeyValidity.Replaced);

        await h.Executor().RunAsync(runId);

        h.Runs.Get(runId).Status.ShouldBe(AgentRunStatuses.Completed);
        h.Client.Calls.ShouldBe(3);
        h.Clients.Received(1).Create(Arg.Any<AgentProfile>(), first);
        h.Clients.Received(1).Create(Arg.Any<AgentProfile>(), second);
        await h.Keys.Received().StillValidAsync(second, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task KeyRemovedBetweenReplaceAndReResolve_FailsWithTheResolverNote()
    {
        var h = new AgentRunHarness(verses: 4, versesPerPackage: 2);
        var credential = OwnKey(h, h.NewRun(), out var runId);
        h.Keys.ResolveAsync(3, AiKeySources.Own, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>())
            .Returns(new AiKeyResolution(credential, null), AiKeyResolution.Fail("Kein API-Schlüssel von Max für Profil p."));
        h.Keys.StillValidAsync(credential, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>()).Returns(AiKeyValidity.Valid, AiKeyValidity.Replaced);

        await h.Executor().RunAsync(runId);

        h.Client.Calls.ShouldBe(1);
        h.Runs.Get(runId).Status.ShouldBe(AgentRunStatuses.Failed);
        h.Runs.Get(runId).StatusNote.ShouldStartWith("Kein API-Schlüssel von Max");
    }

    [Fact]
    public async Task OperatorRun_OfAnAdminDemotedMidRun_StopsAtTheNextPackage()
    {
        var h = new AgentRunHarness(verses: 6, versesPerPackage: 2);
        var runId = h.NewRun();
        h.Runs.Get(runId).KeyUserId = 5;
        h.Runs.Get(runId).KeySource = AiKeySources.Operator;
        var credential = AiCredential.Operator(AiSecret.From("operator-key-from-env-5678"), 5);
        h.Keys.ResolveAsync(5, AiKeySources.Operator, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>()).Returns(new AiKeyResolution(credential, null));
        h.Keys.StillValidAsync(credential, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>())
            .Returns(AiKeyValidity.Valid, AiKeyValidity.Invalid("Betreiberschlüssel nur für Admins. Mit eigenem Schlüssel fortsetzen."));

        await h.Executor().RunAsync(runId);

        h.Client.Calls.ShouldBe(1);
        h.Runs.Get(runId).Status.ShouldBe(AgentRunStatuses.Failed);
        h.Runs.Get(runId).StatusNote.ShouldStartWith("Betreiberschlüssel nur für Admins");
    }

    [Fact]
    public async Task SuccessfulPackages_MarkTheKeyUsed_AtMostOnceAMinute()
    {
        var h = new AgentRunHarness(verses: 6, versesPerPackage: 2);
        var credential = OwnKey(h, h.NewRun(), out var runId);

        await h.Executor().RunAsync(runId);

        h.Client.Calls.ShouldBe(3);
        await h.Keys.Received(1).MarkUsedAsync(credential, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task KeylessProfile_IsNeverChecked()
    {
        var h = new AgentRunHarness(verses: 4, versesPerPackage: 2);
        var runId = h.NewRun();

        await h.Executor().RunAsync(runId);

        h.Runs.Get(runId).Status.ShouldBe(AgentRunStatuses.Completed);
        await h.Keys.DidNotReceive().StillValidAsync(Arg.Any<AiCredential>(), Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>());
        await h.Keys.DidNotReceive().MarkUsedAsync(Arg.Any<AiCredential>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResumedRun_KeepsTheResumeNoteWhileRunning()
    {
        var h = new AgentRunHarness(verses: 2, versesPerPackage: 2);
        var runId = h.NewRun();
        h.Runs.Get(runId).StatusNote = "Resumed by Max (own key).";
        string? whileRunning = null;
        h.Client.Script = (request, _) =>
        {
            whileRunning = h.Runs.Get(runId).StatusNote;
            return Task.FromResult(h.Client.Answer(request));
        };

        await h.Executor().RunAsync(runId);

        whileRunning.ShouldBe("Resumed by Max (own key).");
    }

    /// <summary>The run uses the own key of user 3 (key row 9).</summary>
    private static AiCredential OwnKey(AgentRunHarness h, int newRunId, out int runId)
    {
        runId = newRunId;
        h.Runs.Get(runId).KeyUserId = 3;
        h.Runs.Get(runId).KeySource = AiKeySources.Own;
        var credential = AiCredential.Own(AiSecret.From("own-key-of-user-3-abcdef"), 3, 9, new DateTime(2026, 11, 29, 8, 0, 0, DateTimeKind.Utc));
        h.Keys.ResolveAsync(3, AiKeySources.Own, Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>()).Returns(new AiKeyResolution(credential, null));
        return credential;
    }

    [Fact]
    public async Task ThreeTransientFailuresInARow_FailTheRun()
    {
        var h = new AgentRunHarness(verses: 10, versesPerPackage: 1);
        h.Client.Script = (_, _) => throw new AgentModelException(AgentModelErrorKind.Transient, "HTTP 503");
        var runId = h.NewRun();

        await h.Executor().RunAsync(runId);

        h.Client.Calls.ShouldBe(AgentRunExecutor.MaxConsecutiveTransientFailures);
        h.Runs.Get(runId).Status.ShouldBe(AgentRunStatuses.Failed);
    }

    [Fact]
    public async Task FirstPackageRunsAlone_ThenTheProfileParallelismApplies()
    {
        var h = new AgentRunHarness(verses: 8, versesPerPackage: 1, profileSettings: "MaxParallel=3");
        h.Client.Script = async (request, number) =>
        {
            if (number == 1)
            {
                h.Client.MaxConcurrent.ShouldBe(1, "cache warm-up: nothing else is in flight during the first call");
            }

            await Task.Delay(40);

            return h.Client.Answer(request);
        };
        var runId = h.NewRun();

        await h.Executor().RunAsync(runId);

        h.Runs.Get(runId).Status.ShouldBe(AgentRunStatuses.Completed);
        h.Client.MaxConcurrent.ShouldBe(3);
        h.Proposals.Proposed.Distinct().Count().ShouldBe(8);
    }

    [Fact]
    public async Task NothingLeftToDo_CompletesWithoutACall()
    {
        var h = new AgentRunHarness(verses: 2, versesPerPackage: 2);
        h.Runs.Proposed.Add(AgentRunHarness.RefOf(1));
        h.Runs.Proposed.Add(AgentRunHarness.RefOf(2));
        var runId = h.NewRun();

        await h.Executor().RunAsync(runId);

        h.Client.Calls.ShouldBe(0);
        h.Runs.Get(runId).Status.ShouldBe(AgentRunStatuses.Completed);
    }
}
