using System.Security.Cryptography;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Infrastructure.AiKeys;

namespace UnshackledWord.Infrastructure.Tests.AiKeys;

/// <summary>Roadmap 0032.5: an own key always wins, only an active Admin without a row falls back to the operator key, a failed own key never does.</summary>
public class AiKeyResolverTests
{
    private const int AdminId = 1;
    private const int MaintainerId = 2;
    private const string OwnKey = "own-key-of-the-user-1234";

    private static readonly AiKeyOptions Options =
        AiKeyOptions.FromKeys("k1", new Dictionary<string, byte[]> { ["k1"] = RandomNumberGenerator.GetBytes(32) });

    private readonly IAiKeyRepository _repository = Substitute.For<IAiKeyRepository>();

    public AiKeyResolverTests()
    {
        _repository.ListForUserAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        _repository.GetOwnerAsync(AdminId, Arg.Any<CancellationToken>()).Returns(new AiKeyOwner(AdminId, "Ada", true));
        _repository.GetOwnerAsync(MaintainerId, Arg.Any<CancellationToken>()).Returns(new AiKeyOwner(MaintainerId, "Max", false));
    }

    private static AgentProfile Cloud(bool operatorKey = true) => new()
    {
        Name = "ollama",
        Kind = AgentProviderKinds.Ollama,
        BaseUrl = "https://ollama.com",
        Model = "m",
        OperatorKey = operatorKey ? AiSecret.From("operator-key-from-env-5678") : null,
    };

    private static AgentProfile Local() => new() { Name = "local", Kind = AgentProviderKinds.Ollama, BaseUrl = "http://localhost:11434", Model = "m" };

    private AiKeyResolver Resolver(AiKeyOptions? options = null) => new(_repository, options ?? Options, new AiKeyCipher(options ?? Options));

    private static AiKeyRecord Row(int userId, string? failure = null, string host = "ollama.com", string keyId = "k1") => new()
    {
        Id = 10 + userId,
        UserId = userId,
        Profile = "ollama",
        Kind = AgentProviderKinds.Ollama,
        Host = host,
        MasterKeyId = keyId,
        Last4 = "1234",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = new DateTime(2026, 11, 29, 8, 0, 0, DateTimeKind.Utc),
        LastFailure = failure,
    };

    private void Store(int userId, string? failure = null)
    {
        var row = Row(userId, failure);
        _repository.ListForUserAsync(userId, Arg.Any<CancellationToken>()).Returns([row]);
        var sealedKey = new AiKeyCipher(Options).Encrypt(AiSecret.From(OwnKey), new AiKeyContext(userId, row.Profile, row.Kind, row.Host));
        _repository.GetSealedAsync(userId, "ollama", Arg.Any<CancellationToken>()).Returns(new StoredAiKey(row, sealedKey));
    }

    [Fact]
    public async Task Maintainer_WithoutOwnKey_IsMissing_EvenWithAnOperatorKey()
    {
        var check = await Resolver().CheckAsync(MaintainerId, Cloud(), TestContext.Current.CancellationToken);

        check.Status.ShouldBe(AiKeyStatus.Missing);
        check.CanRun.ShouldBeFalse();
        check.Error!.ShouldContain("Kein eigener Schlüssel");
        check.KeyUserId.ShouldBeNull();
    }

    [Fact]
    public async Task Admin_WithoutOwnKey_RunsOnTheOperatorKey()
    {
        var check = await Resolver().CheckAsync(AdminId, Cloud(), TestContext.Current.CancellationToken);

        check.Status.ShouldBe(AiKeyStatus.Operator);
        check.CanRun.ShouldBeTrue();
        check.KeySource.ShouldBe(AiKeySources.Operator);
        check.KeyUserId.ShouldBe(AdminId);

        var resolved = await Resolver().ResolveAsync(check.KeyUserId, check.KeySource, Cloud(), TestContext.Current.CancellationToken);
        resolved.Credential!.Source.ShouldBe(AiKeySources.Operator);
        resolved.Credential.Secret!.Use(v => v).ShouldBe("operator-key-from-env-5678");
    }

    [Fact]
    public async Task Admin_WithoutOwnKey_AndWithoutOperatorKey_IsMissing()
    {
        (await Resolver().StatusAsync(AdminId, Cloud(operatorKey: false), TestContext.Current.CancellationToken)).ShouldBe(AiKeyStatus.Missing);
    }

    [Fact]
    public async Task Admin_WithARejectedOwnKey_GetsRejected_NotTheOperatorKey()
    {
        Store(AdminId, failure: AiKeyResolver.FailureRejected);

        var check = await Resolver().CheckAsync(AdminId, Cloud(), TestContext.Current.CancellationToken);

        check.Status.ShouldBe(AiKeyStatus.Rejected);
        check.CanRun.ShouldBeFalse("a broken own key is never hidden behind the operator key");
        check.Error!.ShouldContain("abgelehnt");

        var resolved = await Resolver().ResolveAsync(AdminId, AiKeySources.Own, Cloud(), TestContext.Current.CancellationToken);
        resolved.Credential.ShouldBeNull();
        resolved.Error!.ShouldContain("Ada");
    }

    [Fact]
    public async Task OwnKey_WinsOverTheOperatorKey_AndIsDecryptedOnlyByResolve()
    {
        Store(AdminId);

        var check = await Resolver().CheckAsync(AdminId, Cloud(), TestContext.Current.CancellationToken);

        check.Status.ShouldBe(AiKeyStatus.Ok);
        check.KeySource.ShouldBe(AiKeySources.Own);
        await _repository.DidNotReceive().GetSealedAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<CancellationToken>());

        var resolved = await Resolver().ResolveAsync(AdminId, check.KeySource, Cloud(), TestContext.Current.CancellationToken);
        var credential = resolved.Credential!;
        credential.Source.ShouldBe(AiKeySources.Own);
        credential.UserId.ShouldBe(AdminId);
        credential.KeyId.ShouldBe(11);
        credential.UpdatedAt.ShouldBe(new DateTime(2026, 11, 29, 8, 0, 0, DateTimeKind.Utc));
        credential.Secret!.Use(v => v).ShouldBe(OwnKey);
    }

    [Fact]
    public async Task Maintainer_WithOwnKey_CanRun()
    {
        Store(MaintainerId);

        var check = await Resolver().CheckAsync(MaintainerId, Cloud(), TestContext.Current.CancellationToken);

        check.Status.ShouldBe(AiKeyStatus.Ok);
        check.KeyUserId.ShouldBe(MaintainerId);
    }

    [Fact]
    public async Task OperatorRun_OfAUserNoLongerAdmin_FailsAtJobTime()
    {
        var resolved = await Resolver().ResolveAsync(MaintainerId, AiKeySources.Operator, Cloud(), TestContext.Current.CancellationToken);

        resolved.Credential.ShouldBeNull();
        resolved.Error.ShouldBe("Betreiberschlüssel nur für Admins.");
    }

    [Fact]
    public async Task OperatorRun_AfterTheOperatorKeyWasRemoved_Fails()
    {
        var resolved = await Resolver().ResolveAsync(AdminId, AiKeySources.Operator, Cloud(operatorKey: false), TestContext.Current.CancellationToken);

        resolved.Error!.ShouldContain("Kein Betreiberschlüssel");
    }

    [Fact]
    public async Task OwnRun_WhoseKeyWasRemoved_FailsWithTheOwnerName()
    {
        var resolved = await Resolver().ResolveAsync(MaintainerId, AiKeySources.Own, Cloud(), TestContext.Current.CancellationToken);

        resolved.Credential.ShouldBeNull();
        resolved.Error!.ShouldContain("Kein API-Schlüssel von Max");
    }

    [Fact]
    public async Task StoredKeyThatCannotBeDecrypted_IsUnreadable()
    {
        Store(AdminId);
        var otherMaster = AiKeyOptions.FromKeys("k1", new Dictionary<string, byte[]> { ["k1"] = RandomNumberGenerator.GetBytes(32) });

        var resolved = await Resolver(otherMaster).ResolveAsync(AdminId, AiKeySources.Own, Cloud(), TestContext.Current.CancellationToken);

        resolved.Credential.ShouldBeNull();
        resolved.Error!.ShouldContain("nicht gelesen");
    }

    [Fact]
    public async Task LocalProfile_NeedsNoKey_AndTouchesNoTable()
    {
        (await Resolver().StatusAsync(MaintainerId, Local(), TestContext.Current.CancellationToken)).ShouldBe(AiKeyStatus.NotRequired);
        var resolved = await Resolver().ResolveAsync(null, null, Local(), TestContext.Current.CancellationToken);

        resolved.Credential.ShouldBeSameAs(AiCredential.None);
        AiKeyCheck.For(AiKeyStatus.NotRequired, MaintainerId, Local()).KeyUserId.ShouldBeNull();
        await _repository.DidNotReceive().ListForUserAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
        await _repository.DidNotReceive().GetOwnerAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(AiKeyResolver.FailureUnreadable, AiKeyStatus.Unreadable)]
    [InlineData(AiKeyResolver.FailureHostChanged, AiKeyStatus.HostChanged)]
    public void FailedRow_NeverFallsBack(string failure, AiKeyStatus expected)
    {
        AiKeyResolver.Evaluate(Cloud(), Row(AdminId, failure), isActiveAdmin: true, Options).ShouldBe(expected);
    }

    [Fact]
    public void RowOfAnotherHost_IsHostChanged_AndRowOfAnUnknownMasterKey_IsUnreadable()
    {
        AiKeyResolver.Evaluate(Cloud(), Row(AdminId, host: "old.example"), true, Options).ShouldBe(AiKeyStatus.HostChanged);
        AiKeyResolver.Evaluate(Cloud(), Row(AdminId, keyId: "k0"), true, Options).ShouldBe(AiKeyStatus.Unreadable);
    }

    [Fact]
    public void StorageDisabled_StillLetsAnAdminRunOnTheOperatorKey()
    {
        AiKeyResolver.Evaluate(Cloud(), null, true, AiKeyOptions.Disabled).ShouldBe(AiKeyStatus.Operator);
        AiKeyResolver.Evaluate(Cloud(), null, false, AiKeyOptions.Disabled).ShouldBe(AiKeyStatus.StorageDisabled);
    }

    [Fact]
    public async Task Statuses_ReadTheTablesOnce_ForAllProfiles()
    {
        Store(AdminId);

        var statuses = await Resolver().StatusesAsync(AdminId, [Cloud(), Local()], TestContext.Current.CancellationToken);

        statuses["ollama"].ShouldBe(AiKeyStatus.Ok);
        statuses["local"].ShouldBe(AiKeyStatus.NotRequired);
        await _repository.Received(1).ListForUserAsync(AdminId, Arg.Any<CancellationToken>());
        await _repository.Received(1).GetOwnerAsync(AdminId, Arg.Any<CancellationToken>());
    }

    private static readonly DateTime Saved = new(2026, 11, 29, 8, 0, 0, DateTimeKind.Utc);

    private static AiCredential OwnCredential(int userId) => AiCredential.Own(AiSecret.From(OwnKey), userId, 10 + userId, Saved);

    [Fact]
    public async Task StillValid_SameRow_IsValid_NewerRow_IsReplaced()
    {
        _repository.GetUpdatedAtAsync(12, Arg.Any<CancellationToken>()).Returns(Saved, Saved.AddMinutes(5));

        (await Resolver().StillValidAsync(OwnCredential(MaintainerId), Cloud(), TestContext.Current.CancellationToken)).ShouldBe(AiKeyValidity.Valid);
        (await Resolver().StillValidAsync(OwnCredential(MaintainerId), Cloud(), TestContext.Current.CancellationToken)).ShouldBe(AiKeyValidity.Replaced);
    }

    [Fact]
    public async Task StillValid_RemovedRow_IsInvalid_WithTheOwnerName()
    {
        _repository.GetUpdatedAtAsync(12, Arg.Any<CancellationToken>()).Returns((DateTime?)null);

        var validity = await Resolver().StillValidAsync(OwnCredential(MaintainerId), Cloud(), TestContext.Current.CancellationToken);

        validity.Kind.ShouldBe(AiKeyValidityKind.Invalid);
        validity.Error!.ShouldStartWith("Schlüssel entfernt: Max");
        validity.Error.ShouldNotContain(OwnKey);
    }

    [Fact]
    public async Task StillValid_OperatorKey_NeedsAnActiveAdmin()
    {
        var resolver = Resolver();
        var credential = AiCredential.Operator(AiSecret.From("operator-key-from-env-5678"), AdminId);

        (await resolver.StillValidAsync(credential, Cloud(), TestContext.Current.CancellationToken)).ShouldBe(AiKeyValidity.Valid);

        _repository.GetOwnerAsync(AdminId, Arg.Any<CancellationToken>()).Returns(new AiKeyOwner(AdminId, "Ada", false));
        var demoted = await resolver.StillValidAsync(credential, Cloud(), TestContext.Current.CancellationToken);

        demoted.Kind.ShouldBe(AiKeyValidityKind.Invalid);
        demoted.Error!.ShouldStartWith("Betreiberschlüssel nur für Admins");
        await _repository.DidNotReceive().GetUpdatedAtAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StillValid_KeylessProfile_TouchesNoTable()
    {
        (await Resolver().StillValidAsync(AiCredential.None, Local(), TestContext.Current.CancellationToken)).ShouldBe(AiKeyValidity.Valid);
        await _repository.DidNotReceive().GetUpdatedAtAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Rejected_MarksTheResolvedRowVersion_AndTheNoteNamesOwnerAndStatus()
    {
        var note = await Resolver().RejectedAsync(OwnCredential(MaintainerId), Cloud(), 401, TestContext.Current.CancellationToken);

        note.ShouldBe("API-Schlüssel von Max für Profil ollama vom Anbieter abgelehnt (HTTP 401). Unter Konto › KI-Schlüssel ersetzen und fortsetzen.");
        await _repository.Received(1).MarkFailedAsync(12, Saved, AiKeyFailures.Rejected, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Rejected_OperatorKey_MarksNoRow()
    {
        var note = await Resolver().RejectedAsync(AiCredential.Operator(AiSecret.From("operator-key-from-env-5678"), AdminId), Cloud(), 403, TestContext.Current.CancellationToken);

        note.ShouldContain("Betreiberschlüssel für Profil ollama vom Anbieter abgelehnt (HTTP 403)");
        await _repository.DidNotReceive().MarkFailedAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MarkUsed_OwnKeyOnly()
    {
        await Resolver().MarkUsedAsync(OwnCredential(MaintainerId), TestContext.Current.CancellationToken);
        await Resolver().MarkUsedAsync(AiCredential.Operator(AiSecret.From("operator-key-from-env-5678"), AdminId), TestContext.Current.CancellationToken);
        await Resolver().MarkUsedAsync(AiCredential.None, TestContext.Current.CancellationToken);

        await _repository.Received(1).MarkUsedAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
        await _repository.Received(1).MarkUsedAsync(12, Saved, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Resolve_UndecryptableKey_MarksTheRowUnreadable()
    {
        var row = Row(MaintainerId);
        var other = AiKeyOptions.FromKeys("k1", new Dictionary<string, byte[]> { ["k1"] = RandomNumberGenerator.GetBytes(32) });
        var sealedKey = new AiKeyCipher(other).Encrypt(AiSecret.From(OwnKey), new AiKeyContext(MaintainerId, row.Profile, row.Kind, row.Host));
        _repository.GetSealedAsync(MaintainerId, "ollama", Arg.Any<CancellationToken>()).Returns(new StoredAiKey(row, sealedKey));

        var resolved = await Resolver().ResolveAsync(MaintainerId, AiKeySources.Own, Cloud(), TestContext.Current.CancellationToken);

        resolved.Credential.ShouldBeNull();
        resolved.Error!.ShouldContain("Master-Schlüssel geändert");
        await _repository.Received(1).MarkFailedAsync(row.Id, row.UpdatedAt, AiKeyFailures.Unreadable, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Resolve_UnknownMasterKeyId_MarksTheRowUnreadable()
    {
        var row = Row(MaintainerId, keyId: "k0");
        _repository.GetSealedAsync(MaintainerId, "ollama", Arg.Any<CancellationToken>()).Returns(new StoredAiKey(row, new SealedAiKey("k0", new byte[12], new byte[8], new byte[16])));

        (await Resolver().ResolveAsync(MaintainerId, AiKeySources.Own, Cloud(), TestContext.Current.CancellationToken)).Credential.ShouldBeNull();

        await _repository.Received(1).MarkFailedAsync(row.Id, row.UpdatedAt, AiKeyFailures.Unreadable, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Resolve_ProfileOnAnotherHost_MarksTheRowHostChanged()
    {
        var row = Row(MaintainerId, host: "old.example");
        _repository.GetSealedAsync(MaintainerId, "ollama", Arg.Any<CancellationToken>()).Returns(new StoredAiKey(row, new SealedAiKey("k1", new byte[12], new byte[8], new byte[16])));

        var resolved = await Resolver().ResolveAsync(MaintainerId, AiKeySources.Own, Cloud(), TestContext.Current.CancellationToken);

        resolved.Error!.ShouldContain("anderen Host");
        await _repository.Received(1).MarkFailedAsync(row.Id, row.UpdatedAt, AiKeyFailures.HostChanged, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Resolve_RowAlreadyRejected_IsNotMarkedAgain()
    {
        Store(MaintainerId, AiKeyFailures.Rejected);

        (await Resolver().ResolveAsync(MaintainerId, AiKeySources.Own, Cloud(), TestContext.Current.CancellationToken)).Error!.ShouldContain("abgelehnt");

        await _repository.DidNotReceive().MarkFailedAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
