using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Application.Features.Composition.Review;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Application.Tests.Features.Composition;

/// <summary>Roadmap 0034.13: the cycle rule, the human editor, confirm (single, bulk), reject, with an in-memory repository that follows the SQL.</summary>
public class CompositionReviewTests
{
    private const int UserId = 7;

    private static readonly CompositionLexiconRow[] Lexicon =
    [
        new("G0094", CompositionLanguage.Greek, "ἀδικία", "adikia", "injustice"),
        new("G1342", CompositionLanguage.Greek, "δίκαιος", "dikaios", "just"),
        new("G1909", CompositionLanguage.Greek, "ἐπί", "epi", "upon"),
        new("G0906G", CompositionLanguage.Greek, "βάλλω", "ballo", "to throw"),
        new("G1911", CompositionLanguage.Greek, "ἐπιβάλλω", "epiballo", "to lay on"),
        new("G0001", CompositionLanguage.Greek, "Α", null, "alpha"),
        new("H1254A", CompositionLanguage.Hebrew, "בָּרָא", "bara", "to create"),
    ];

    private static CompositionPartInput Part(string kind, string? key = null, string? form = null, bool hedged = false) => new() { Kind = kind, Key = key, Form = form, Hedged = hedged };

    private static (CompositionReviewService Service, FakeReviewRepository Repository) Create()
    {
        var repository = new FakeReviewRepository(Lexicon);

        return (new CompositionReviewService(repository), repository);
    }

    // ---- cycle rule --------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Cycle_IsFoundThroughAChain_WithThePath()
    {
        var graph = new Dictionary<string, IReadOnlyList<string>> { ["G1342"] = ["G1909"], ["G1909"] = ["G0094"] };

        var cycle = CompositionCycleCheck.FindCycle("G0094", ["G1342"], graph);

        cycle.ShouldBe(["G0094", "G1342", "G1909", "G0094"]);
        CompositionCycleCheck.Message(cycle!).ShouldContain("G0094 → G1342 → G1909 → G0094");
    }

    [Fact]
    public void Cycle_IsNull_WhenNoChainLeadsBack_AndTerminatesOnAnExistingLoop()
    {
        var graph = new Dictionary<string, IReadOnlyList<string>> { ["G1342"] = ["G1909"], ["G1909"] = ["G1342"] };

        CompositionCycleCheck.FindCycle("G0094", ["G1342", "G0906G"], graph).ShouldBeNull();
    }

    // ---- human editor ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Edit_SavesAHumanSet_Confirmed_WithTheUser_AndTheSetIsPublic()
    {
        var (service, repository) = Create();
        repository.AddProposal("G0094", "links", [("prefix", null, "ἀ-"), ("stem", "G1342", null)]);

        var result = await service.SaveHumanAsync(new PutCompositionEntryRequest { Strongs = "G0094", Outcome = "links", Parts = [Part("prefix", form: "ἀ-"), Part("stem", "G1342")] }, UserId);

        result.Outcome.ShouldBe(CompositionReviewOutcome.Ok);
        var entry = result.Value!;
        entry.State.ShouldBe("links");
        entry.Confirmed!.Source.ShouldBe("human");
        entry.Confirmed.UserId.ShouldBe(UserId);
        entry.Confirmed.Note.ShouldBeNull();
        entry.Confirmed.Parts.Select(p => (p.Position, p.Kind, p.Key, p.Form)).ShouldBe([(1, "prefix", null, "ἀ-"), (2, "stem", "G1342", null)]);
        entry.Confirmed.Parts[1].Lemma.ShouldBe("δίκαιος");
        entry.Proposed.ShouldBeNull();
        entry.Language.ShouldBe("greek");
    }

    [Theory]
    [InlineData("primitive")]
    [InlineData("foreign")]
    [InlineData("unknown")]
    public async Task Edit_AcceptsAnOutcomeWithoutParts(string outcome)
    {
        var (service, _) = Create();

        var result = await service.SaveHumanAsync(new PutCompositionEntryRequest { Strongs = "G0094", Outcome = outcome, Note = "checked by hand" }, UserId);

        result.Outcome.ShouldBe(CompositionReviewOutcome.Ok);
        result.Value!.Confirmed!.Outcome.ShouldBe(outcome);
        result.Value.Confirmed.Note.ShouldBe("checked by hand");
        result.Value.Confirmed.Parts.ShouldBeEmpty();
    }

    [Fact]
    public async Task Edit_IsHeldToTheValidatorRules()
    {
        var (service, _) = Create();

        // stem not last
        (await service.SaveHumanAsync(new PutCompositionEntryRequest { Strongs = "G0094", Outcome = "links", Parts = [Part("stem", "G1342"), Part("prefix", "G1909")] }, UserId))
            .Outcome.ShouldBe(CompositionReviewOutcome.Invalid);

        // key outside the lexicon
        var missing = await service.SaveHumanAsync(new PutCompositionEntryRequest { Strongs = "G0094", Outcome = "links", Parts = [Part("stem", "G9999")] }, UserId);
        missing.Outcome.ShouldBe(CompositionReviewOutcome.Invalid);
        missing.Errors[0].ShouldContain("does not exist in the lexicon");

        // a Greek word cannot be formed from a Hebrew word (only borrowedFrom may cross)
        (await service.SaveHumanAsync(new PutCompositionEntryRequest { Strongs = "G0094", Outcome = "links", Parts = [Part("derivedFrom", "H1254A")] }, UserId))
            .Outcome.ShouldBe(CompositionReviewOutcome.Invalid);
        (await service.SaveHumanAsync(new PutCompositionEntryRequest { Strongs = "G0094", Outcome = "links", Parts = [Part("borrowedFrom", "H1254A")] }, UserId))
            .Outcome.ShouldBe(CompositionReviewOutcome.Ok);

        // the entry itself, a form outside the closed prefix table, parts for a primitive
        (await service.SaveHumanAsync(new PutCompositionEntryRequest { Strongs = "G0094", Outcome = "links", Parts = [Part("derivedFrom", "G0094")] }, UserId)).Outcome.ShouldBe(CompositionReviewOutcome.Invalid);
        (await service.SaveHumanAsync(new PutCompositionEntryRequest { Strongs = "G0094", Outcome = "links", Parts = [Part("prefix", form: "xyz-")] }, UserId)).Outcome.ShouldBe(CompositionReviewOutcome.Invalid);
        (await service.SaveHumanAsync(new PutCompositionEntryRequest { Strongs = "G0094", Outcome = "primitive", Parts = [Part("stem", "G1342")] }, UserId)).Outcome.ShouldBe(CompositionReviewOutcome.Invalid);
    }

    [Fact]
    public async Task Edit_NeedsNoCandidateListAndNoNote_ForAKeyOfTheLexicon()
    {
        var (service, _) = Create();

        // G0906G is in no package: the AI would be flagged, a human may name it
        var result = await service.SaveHumanAsync(new PutCompositionEntryRequest { Strongs = "G1911", Outcome = "links", Parts = [Part("prefix", "G1909"), Part("stem", "G0906G")] }, UserId);

        result.Outcome.ShouldBe(CompositionReviewOutcome.Ok);
        result.Value!.Confirmed!.Note.ShouldBeNull();
    }

    [Fact]
    public async Task Edit_RefusesACycle_WithAClearMessage_AndWritesNothing()
    {
        var (service, repository) = Create();
        repository.AddConfirmed("G1342", "links", "text-parse", [("derivedFrom", "G0094", null)]);

        var result = await service.SaveHumanAsync(new PutCompositionEntryRequest { Strongs = "G0094", Outcome = "links", Parts = [Part("derivedFrom", "G1342")] }, UserId);

        result.Outcome.ShouldBe(CompositionReviewOutcome.Cycle);
        result.Errors.Single().ShouldContain("G0094 → G1342 → G0094");
        repository.Entry("G0094").Checks.ShouldBeEmpty();
    }

    [Fact]
    public async Task Edit_UnknownKey_IsNotFound()
    {
        var (service, _) = Create();

        (await service.SaveHumanAsync(new PutCompositionEntryRequest { Strongs = "G9998", Outcome = "primitive" }, UserId)).Outcome.ShouldBe(CompositionReviewOutcome.NotFound);
        (await service.SaveHumanAsync(new PutCompositionEntryRequest { Strongs = "g94", Outcome = "primitive" }, UserId)).Outcome.ShouldBe(CompositionReviewOutcome.Invalid);
    }

    [Fact]
    public async Task Edit_ReplacesAConfirmedSetOfAnySource_AndAHumanSetIsNotTouchedByTheAiWriterOrTheSelection()
    {
        var (service, repository) = Create();
        repository.AddConfirmed("G0094", "links", "ai", [("stem", "G1342", null)]);

        await service.SaveHumanAsync(new PutCompositionEntryRequest { Strongs = "G0094", Outcome = "primitive" }, UserId);

        var entry = repository.Entry("G0094");
        entry.CheckOf("confirmed")!.Source.ShouldBe("human");
        entry.LinksOf("confirmed").ShouldBeEmpty();

        // the AI selection never sends the entry, not even with "Geprüfte erneut prüfen", and the validator drops an answer for it
        var selectable = new CompositionSelectable("G0094", CompositionLanguage.Greek, false, entry.Checks.Select(c => new CompositionCheckRef(c.Status, c.Source)).ToList());
        CompositionBatchOrder.IsSelectable(selectable, CompositionLanguage.Greek, includeChecked: true).ShouldBeFalse();

        var input = new CompositionInput("G0094", CompositionLanguage.Greek, "ἀδικία", Existing: new CompositionExistingSet("human", "primitive", []));
        var answer = new CompositionAnswerRow("G0094", "links", "high", [new CompositionAnswerPart("stem", "G1342", null, 1, false)], "x");
        CompositionAnswerValidator.Check(input, answer, new CompositionValidationContext([])).Kind.ShouldBe(CompositionVerdictKind.Dropped);
    }

    // ---- confirm -----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Confirm_MovesTheProposalOverTheConfirmedSet_AndMakesItPublic()
    {
        var (service, repository) = Create();
        repository.AddConfirmed("G0094", "primitive", "text-parse", []);
        repository.AddProposal("G0094", "links", [("prefix", null, "ἀ-"), ("stem", "G1342", null)], runId: 5);

        var result = await service.ConfirmAsync(new ConfirmCompositionProposalsRequest { Keys = ["G0094"] }, UserId);

        result.Outcome.ShouldBe(CompositionReviewOutcome.Ok);
        var entry = result.Value!.Entries.Single();
        entry.State.ShouldBe("links");
        entry.Proposed.ShouldBeNull();
        entry.Confirmed!.Source.ShouldBe("ai");
        entry.Confirmed.AgentRunId.ShouldBe(5);
        entry.Confirmed.UserId.ShouldBe(UserId);
        entry.Confirmed.Parts.Count.ShouldBe(2);
        result.Value.Done.ShouldBe(["G0094"]);
    }

    [Fact]
    public async Task Confirm_OverAHumanSet_IsRefused_UnlessExplicit()
    {
        var (service, repository) = Create();
        repository.AddConfirmed("G0094", "primitive", "human", []);
        repository.AddProposal("G0094", "links", [("stem", "G1342", null)]);

        var refused = await service.ConfirmAsync(new ConfirmCompositionProposalsRequest { Keys = ["G0094"] }, UserId);
        refused.Outcome.ShouldBe(CompositionReviewOutcome.HumanProtected);
        refused.Errors.Single().ShouldContain("replaceHuman");
        repository.Entry("G0094").CheckOf("confirmed")!.Source.ShouldBe("human");
        repository.Entry("G0094").CheckOf("proposed").ShouldNotBeNull();

        var explicitly = await service.ConfirmAsync(new ConfirmCompositionProposalsRequest { Keys = ["G0094"], ReplaceHuman = true }, UserId);
        explicitly.Outcome.ShouldBe(CompositionReviewOutcome.Ok);
        explicitly.Value!.Entries.Single().Confirmed!.Source.ShouldBe("ai");
    }

    [Fact]
    public async Task Confirm_WithoutAProposal_IsNoProposal()
    {
        var (service, _) = Create();

        (await service.ConfirmAsync(new ConfirmCompositionProposalsRequest { Keys = ["G0094"] }, UserId)).Outcome.ShouldBe(CompositionReviewOutcome.NoProposal);
    }

    [Fact]
    public async Task Confirm_ARunProposalThatNowClosesACycle_IsRefused()
    {
        var (service, repository) = Create();
        repository.AddProposal("G0094", "links", [("derivedFrom", "G1342", null)]);
        repository.AddConfirmed("G1342", "links", "text-parse", [("derivedFrom", "G0094", null)]);

        var result = await service.ConfirmAsync(new ConfirmCompositionProposalsRequest { Keys = ["G0094"] }, UserId);

        result.Outcome.ShouldBe(CompositionReviewOutcome.Cycle);
        result.Errors.Single().ShouldContain("G0094 → G1342 → G0094");
        repository.Entry("G0094").CheckOf("proposed").ShouldNotBeNull();
    }

    [Fact]
    public async Task BulkConfirm_ConfirmsTheRunsProposals_SkipsHumanAndCycles_AndNeedsHigh()
    {
        var (service, repository) = Create();
        repository.AddProposal("G0094", "links", [("stem", "G1342", null)], runId: 9);
        repository.AddProposal("G1911", "links", [("prefix", "G1909", null), ("stem", "G0906G", null)], runId: 9);
        repository.AddProposal("G0001", "primitive", [], runId: 9);
        repository.AddConfirmed("G0001", "primitive", "human", []);
        repository.AddProposal("G1342", "links", [("derivedFrom", "G0094", null)], runId: 9);
        repository.AddProposal("G1909", "primitive", [], runId: 4);

        (await service.ConfirmAsync(new ConfirmCompositionProposalsRequest { RunId = 9 }, UserId)).Outcome.ShouldBe(CompositionReviewOutcome.Invalid);

        var result = await service.ConfirmAsync(new ConfirmCompositionProposalsRequest { RunId = 9, Confidence = "high", ReplaceHuman = true }, UserId);

        result.Outcome.ShouldBe(CompositionReviewOutcome.Ok);
        result.Value!.Done.Order().ToList().ShouldBe(["G0094", "G1911"]);
        result.Value.Skipped.Select(s => s.Key).Order().ToList().ShouldBe(["G0001", "G1342"]);
        result.Value.Skipped.Single(s => s.Key == "G0001").Reason.ShouldContain("human set");
        result.Value.Skipped.Single(s => s.Key == "G1342").Reason.ShouldContain("Cycle");
        result.Value.Entries.ShouldBeEmpty();
        repository.Entry("G1909").CheckOf("proposed").ShouldNotBeNull();
        repository.Entry("G0001").CheckOf("confirmed")!.Source.ShouldBe("human");
    }

    [Fact]
    public async Task Confirm_NeedsKeysOrARun_NotBoth()
    {
        var (service, _) = Create();

        (await service.ConfirmAsync(new ConfirmCompositionProposalsRequest(), UserId)).Outcome.ShouldBe(CompositionReviewOutcome.Invalid);
        (await service.ConfirmAsync(new ConfirmCompositionProposalsRequest { Keys = ["G0094"], RunId = 1, Confidence = "high" }, UserId)).Outcome.ShouldBe(CompositionReviewOutcome.Invalid);
    }

    // ---- reject and list ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Reject_DeletesOnlyTheProposalAndItsCheckRow()
    {
        var (service, repository) = Create();
        repository.AddConfirmed("G0094", "links", "ai", [("stem", "G1342", null)]);
        repository.AddProposal("G0094", "primitive", []);
        repository.AddProposal("G1911", "links", [("prefix", "G1909", null), ("stem", "G0906G", null)]);

        var result = await service.RejectAsync(new RejectCompositionProposalsRequest { Keys = ["G0094", "G1911", "G0001"] });

        result.Outcome.ShouldBe(CompositionReviewOutcome.Ok);
        result.Value!.Done.ShouldBe(["G0094", "G1911"]);
        result.Value.Skipped.Single().Key.ShouldBe("G0001");
        var entry = repository.Entry("G0094");
        entry.CheckOf("proposed").ShouldBeNull();
        entry.CheckOf("confirmed")!.Outcome.ShouldBe("links");
        entry.LinksOf("confirmed").Count().ShouldBe(1);
        repository.Entry("G1911").Links.ShouldBeEmpty();
    }

    [Fact]
    public async Task Reject_OneKeyWithoutAProposal_IsNoProposal()
    {
        var (service, _) = Create();

        (await service.RejectAsync(new RejectCompositionProposalsRequest { Keys = ["G0094"] })).Outcome.ShouldBe(CompositionReviewOutcome.NoProposal);
    }

    [Fact]
    public async Task List_FiltersByLanguageAndRun_Pages_AndShowsTheConfirmedSetBeside()
    {
        var (service, repository) = Create();
        repository.AddProposal("G0094", "links", [("stem", "G1342", null)], runId: 3);
        repository.AddConfirmed("G0094", "primitive", "text-parse", []);
        repository.AddProposal("G1911", "primitive", [], runId: 4);
        repository.AddProposal("H1254A", "primitive", [], runId: 3);

        var all = (await service.ListAsync(new ListCompositionProposalsRequest { PageSize = 2 })).Value!;
        all.Total.ShouldBe(3);
        all.Entries.Select(e => e.Key).ShouldBe(["G0094", "G1911"]);
        all.Entries[0].Confirmed!.Outcome.ShouldBe("primitive");
        all.Entries[0].Proposed!.Parts.Single().Lemma.ShouldBe("δίκαιος");
        all.Entries[0].Proposed!.Confidence.ShouldBe("high");

        (await service.ListAsync(new ListCompositionProposalsRequest { PageSize = 2, Page = 2 })).Value!.Entries.Select(e => e.Key).ShouldBe(["H1254A"]);
        (await service.ListAsync(new ListCompositionProposalsRequest { Lang = "hebrew" })).Value!.Entries.Select(e => e.Key).ShouldBe(["H1254A"]);
        (await service.ListAsync(new ListCompositionProposalsRequest { Lang = "greek", RunId = 3 })).Value!.Entries.Select(e => e.Key).ShouldBe(["G0094"]);
        (await service.ListAsync(new ListCompositionProposalsRequest { Lang = "klingon" })).Outcome.ShouldBe(CompositionReviewOutcome.Invalid);
    }

    [Fact]
    public async Task GetEntry_ReturnsBothSets_AndTheStateFromTheConfirmedCheckOnly()
    {
        var (service, repository) = Create();
        repository.AddProposal("G0094", "links", [("stem", "G1342", null)]);

        var proposalOnly = (await service.GetEntryAsync("G0094")).Value!;
        proposalOnly.State.ShouldBe("unchecked");
        proposalOnly.Proposed.ShouldNotBeNull();
        proposalOnly.Confirmed.ShouldBeNull();

        (await service.GetEntryAsync("G9998")).Outcome.ShouldBe(CompositionReviewOutcome.NotFound);
        (await service.GetEntryAsync("nope")).Outcome.ShouldBe(CompositionReviewOutcome.Invalid);
    }

    [Fact]
    public async Task GetLexiconText_CleansTheStepText_AndReadsTheDictionaryOfTheBaseNumber()
    {
        var (service, repository) = Create();
        repository.LexiconTexts["G0906G"] = "<b>βάλλω</b><br/>to  throw";
        repository.DictionaryTexts["G0906"] = new CompositionLexiconText(null, " a primary verb ", "to throw", "");

        var text = (await service.GetLexiconTextAsync("G0906G")).Value!;

        text.Key.ShouldBe("G0906G");
        text.Definition.ShouldBe("βάλλω to throw");
        text.DefinitionTruncated.ShouldBeNull();
        text.Derivation.ShouldBe("a primary verb");
        text.StrongsDef.ShouldBe("to throw");
        text.KjvDef.ShouldBeNull();
        repository.LastLexiconBaseKey.ShouldBe("G0906");
    }

    [Fact]
    public async Task GetLexiconText_ShortensALongText_AndAnswersNotFoundWithoutAnyText()
    {
        var (service, repository) = Create();
        repository.LexiconTexts["G1342"] = string.Join(' ', Enumerable.Repeat("righteous", 600));

        var text = (await service.GetLexiconTextAsync("G1342")).Value!;
        text.Definition!.Length.ShouldBeLessThanOrEqualTo(CompositionReviewService.MaxDefinitionLength + 1);
        text.DefinitionTruncated.ShouldBe(true);
        text.Derivation.ShouldBeNull();

        (await service.GetLexiconTextAsync("G9998")).Outcome.ShouldBe(CompositionReviewOutcome.NotFound);
        (await service.GetLexiconTextAsync("nope")).Outcome.ShouldBe(CompositionReviewOutcome.Invalid);
    }
}

/// <summary>In-memory repository with the semantics of <c>CompositionReviewRepository</c> (confirm moves, reject deletes the proposal, human replaces both).</summary>
internal sealed class FakeReviewRepository : ICompositionReviewRepository
{
    private readonly Dictionary<string, CompositionLexiconRow> _lexicon;
    private readonly List<StrongsCompositionLinkDbo> _links = [];
    private readonly List<StrongsCompositionCheckDbo> _checks = [];

    public FakeReviewRepository(IEnumerable<CompositionLexiconRow> lexicon)
    {
        _lexicon = lexicon.ToDictionary(l => l.Key, StringComparer.Ordinal);
    }

    public void AddProposal(string key, string outcome, (string Kind, string? Key, string? Form)[] parts, int? runId = null) => Add(key, "proposed", outcome, "ai", parts, runId);

    public void AddConfirmed(string key, string outcome, string source, (string Kind, string? Key, string? Form)[] parts) => Add(key, "confirmed", outcome, source, parts, null);

    public StrongsCompositionEntry Entry(string key) => new(key, _links.Where(l => l.ParentKey == key).ToList(), _checks.Where(c => c.Key == key).ToList());

    private void Add(string key, string status, string outcome, string source, (string Kind, string? Key, string? Form)[] parts, int? runId)
    {
        _checks.Add(new StrongsCompositionCheckDbo { Key = key, Status = status, Outcome = outcome, Source = source, AgentRunId = runId, UpdatedAt = DateTimeOffset.UtcNow });
        _links.AddRange(parts.Select((p, i) => new StrongsCompositionLinkDbo
        {
            ParentKey = key, Status = status, Position = (short)(i + 1), ComponentKey = p.Key, ComponentForm = p.Form, Kind = p.Kind, Source = source, AgentRunId = runId, UpdatedAt = DateTimeOffset.UtcNow,
        }));
    }

    public Task<IReadOnlyList<CompositionLexiconRow>> GetLexiconAsync(IReadOnlyCollection<string> keys, CancellationToken token = default) =>
        Task.FromResult<IReadOnlyList<CompositionLexiconRow>>(keys.Distinct().Where(_lexicon.ContainsKey).Select(k => _lexicon[k]).ToList());

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetConfirmedGraphAsync(IReadOnlyCollection<string> from, CancellationToken token = default)
    {
        var edges = _links.Where(l => l.Status == "confirmed" && l.ComponentKey is not null).GroupBy(l => l.ParentKey).ToDictionary(g => g.Key, g => g.Select(l => l.ComponentKey!).ToList());
        var seen = new HashSet<string>();
        var stack = new Stack<string>(from);
        var result = new Dictionary<string, IReadOnlyList<string>>();

        while (stack.Count > 0)
        {
            var key = stack.Pop();

            if (seen.Add(key) && edges.TryGetValue(key, out var next))
            {
                result[key] = next;
                next.ForEach(stack.Push);
            }
        }

        return Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>>(result);
    }

    /// <summary>STEP lexicon text by key.</summary>
    public Dictionary<string, string> LexiconTexts { get; } = new(StringComparer.Ordinal);

    /// <summary>Dictionary rows by base key (the <c>Lexicon</c> field is ignored).</summary>
    public Dictionary<string, CompositionLexiconText> DictionaryTexts { get; } = new(StringComparer.Ordinal);

    public string? LastLexiconBaseKey { get; private set; }

    public Task<CompositionLexiconText> GetLexiconTextAsync(string key, string? baseKey, CancellationToken token = default)
    {
        LastLexiconBaseKey = baseKey;
        var dictionary = baseKey is not null && DictionaryTexts.TryGetValue(baseKey, out var row) ? row : null;

        return Task.FromResult(new CompositionLexiconText(LexiconTexts.GetValueOrDefault(key), dictionary?.Derivation, dictionary?.StrongsDef, dictionary?.KjvDef));
    }

    public Task<IReadOnlyList<StrongsCompositionEntry>> GetEntriesAsync(IReadOnlyCollection<string> keys, CancellationToken token = default) =>
        Task.FromResult<IReadOnlyList<StrongsCompositionEntry>>(keys.Distinct().Select(Entry).ToList());

    public Task<CompositionProposalPage> ListProposedKeysAsync(int? languageId, int? runId, int skip, int take, CancellationToken token = default)
    {
        var keys = _checks
            .Where(c => c.Status == "proposed" && (runId is null || c.AgentRunId == runId) && (languageId is null || (_lexicon.TryGetValue(c.Key, out var l) && l.LanguageId == languageId)))
            .Select(c => c.Key).Order(StringComparer.Ordinal).ToList();

        return Task.FromResult(new CompositionProposalPage(keys.Count, keys.Skip(skip).Take(take).ToList()));
    }

    public Task<IReadOnlyList<string>> GetProposedKeysOfRunAsync(int runId, CancellationToken token = default) =>
        Task.FromResult<IReadOnlyList<string>>(_checks.Where(c => c.Status == "proposed" && c.AgentRunId == runId).Select(c => c.Key).Order(StringComparer.Ordinal).ToList());

    public Task SaveHumanAsync(string key, CompositionPlan plan, int userId, CancellationToken token = default)
    {
        _links.RemoveAll(l => l.ParentKey == key);
        _checks.RemoveAll(c => c.Key == key);
        _checks.Add(new StrongsCompositionCheckDbo { Key = key, Status = "confirmed", Outcome = plan.Outcome, Source = "human", UserId = userId, Note = plan.Note, UpdatedAt = DateTimeOffset.UtcNow });
        _links.AddRange(plan.Parts.Select(p => new StrongsCompositionLinkDbo
        {
            ParentKey = key, Status = "confirmed", Position = (short)p.Position, ComponentKey = p.ComponentKey, ComponentForm = p.ComponentForm, Kind = p.Kind, Hedged = p.Hedged, Source = "human", UserId = userId, UpdatedAt = DateTimeOffset.UtcNow,
        }));

        return Task.CompletedTask;
    }

    public Task<CompositionMoveStatus> ConfirmAsync(string key, int userId, bool replaceHuman, CancellationToken token = default)
    {
        var proposed = _checks.FirstOrDefault(c => c.Key == key && c.Status == "proposed");

        if (proposed is null)
        {
            return Task.FromResult(CompositionMoveStatus.NoProposal);
        }

        if (!replaceHuman && _checks.Any(c => c.Key == key && c.Status == "confirmed" && c.Source == "human"))
        {
            return Task.FromResult(CompositionMoveStatus.HumanProtected);
        }

        _links.RemoveAll(l => l.ParentKey == key && l.Status == "confirmed");
        _checks.RemoveAll(c => c.Key == key && c.Status == "confirmed");
        proposed.Status = "confirmed";
        proposed.UserId = userId;
        _links.Where(l => l.ParentKey == key && l.Status == "proposed").ToList().ForEach(l =>
        {
            l.Status = "confirmed";
            l.UserId = userId;
        });

        return Task.FromResult(CompositionMoveStatus.Confirmed);
    }

    public Task<bool> RejectAsync(string key, CancellationToken token = default)
    {
        _links.RemoveAll(l => l.ParentKey == key && l.Status == "proposed");

        return Task.FromResult(_checks.RemoveAll(c => c.Key == key && c.Status == "proposed") > 0);
    }
}
