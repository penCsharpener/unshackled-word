using System.Text.Json;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Application.Tests.Features.AgentMapping;

public class AgentExampleExporterTests
{
    [Fact]
    public async Task AnswerKeepsHintsSilent_AndWritesChangedTokensAndLemmas()
    {
        var record = new AgentProposalRecord
        {
            Id = 7,
            BibleBookId = 1,
            Chapter = 1,
            Verse = 1,
            Language = "hebrew",
            Status = AgentProposalStatuses.Open,
            // Word 10 keeps its hint (101), word 11 moves from hint 102 to 103, word 12 is new (lemma changes too).
            LinksJson = """[{"elbWordId":10,"stepWordId":101},{"elbWordId":11,"stepWordId":103},{"elbWordId":12,"stepWordId":102}]""",
            LemmasJson = """[{"elbWordId":12,"lemma":"Gott","stts":"NN"}]""",
        };

        var map = new AgentPackageMap { Language = "hebrew", Mode = AgentModes.Redo, BookId = 1 };
        var verse = new AgentVerseMap { Ref = "1Mo 1:1", Chapter = 1, Verse = 1 };
        verse.German["g1"] = new AgentGermanMap { Id = 10, Text = "Im" };
        verse.German["g2"] = new AgentGermanMap { Id = 11, Text = "Anfang" };
        verse.German["g3"] = new AgentGermanMap { Id = 12, Text = "Gott", Lemma = "Got", Stts = "NN" };
        verse.Source["s1"] = new AgentSourceMap { Id = 101 };
        verse.Source["s2"] = new AgentSourceMap { Id = 102 };
        verse.Source["s3"] = new AgentSourceMap { Id = 103 };
        verse.Hints.Add(new AgentLinkMap { G = "g1", S = "s1" });
        verse.Hints.Add(new AgentLinkMap { G = "g2", S = "s2" });
        map.Verses["v1"] = verse;

        var exporter = new AgentExampleExporter(new FakeReview(record), new FakeBuilder(map), Substitute.For<IAgentDataRepository>());
        var result = await exporter.ExportAsync(new GetAgentExampleRequest { Id = 7 }, 1);

        result.Outcome.ShouldBe(AgentExampleOutcome.Ok);
        var example = result.Example!;
        example.Ref.ShouldBe("1Mo 1:1");
        example.PromptVersion.ShouldBe("hebrew-v2");
        example.AnswerJson.ShouldBe("""{"packageId":"p_example","verses":[{"v":"v1","links":[["g2","s3"],["g3","s2"]],"added":[],"lemmas":[["g3","Gott"]],"parts":[],"unmapped":[]}]}""");
        example.Markdown.ShouldContain("## Example: 1Mo 1:1 [UNCONFIRMED]");
        using var package = JsonDocument.Parse(example.PackageJson);
        package.RootElement.GetProperty("packageId").GetString().ShouldBe("p_example");
    }

    [Fact]
    public async Task LemmaMode_IsRejected_AndUnknownProposalIsNotFound()
    {
        var exporter = new AgentExampleExporter(new FakeReview(null), new FakeBuilder(new AgentPackageMap()), Substitute.For<IAgentDataRepository>());

        (await exporter.ExportAsync(new GetAgentExampleRequest { Id = 1, Mode = "lemma" }, 1)).Outcome.ShouldBe(AgentExampleOutcome.BadRequest);
        (await exporter.ExportAsync(new GetAgentExampleRequest { Id = 1 }, 1)).Outcome.ShouldBe(AgentExampleOutcome.NotFound);
    }

    [Fact]
    public async Task ProposalExport_OpenWordWithoutLink_IsUnmappedTodo_HintedWordWithoutLinkToo()
    {
        // g1 has a hint and a matching link (silent), g2 has a hint but no link, g3 has neither: both must be accounted for (prompt rule).
        var record = new AgentProposalRecord
        {
            Id = 8, BibleBookId = 1, Chapter = 1, Verse = 1, Language = "hebrew", Status = AgentProposalStatuses.Open,
            LinksJson = """[{"elbWordId":10,"stepWordId":101}]""",
        };
        var map = new AgentPackageMap { Language = "hebrew", Mode = AgentModes.Redo, BookId = 1 };
        var verse = new AgentVerseMap { Ref = "1Mo 1:1", Chapter = 1, Verse = 1 };
        verse.German["g1"] = new AgentGermanMap { Id = 10 };
        verse.German["g2"] = new AgentGermanMap { Id = 11 };
        verse.German["g3"] = new AgentGermanMap { Id = 12 };
        verse.Source["s1"] = new AgentSourceMap { Id = 101 };
        verse.Source["s2"] = new AgentSourceMap { Id = 102 };
        verse.Hints.Add(new AgentLinkMap { G = "g1", S = "s1" });
        verse.Hints.Add(new AgentLinkMap { G = "g2", S = "s2" });
        map.Verses["v1"] = verse;

        var exporter = new AgentExampleExporter(new FakeReview(record), new FakeBuilder(map), Substitute.For<IAgentDataRepository>());
        var example = (await exporter.ExportAsync(new GetAgentExampleRequest { Id = 8, Number = 2 }, 1)).Example!;

        example.AnswerJson.ShouldBe("""{"packageId":"p_example2","verses":[{"v":"v1","links":[],"added":[],"lemmas":[],"parts":[],"unmapped":[["g2","TODO: reason"],["g3","TODO: reason"]]}]}""");
        example.Warnings.Count(w => w.EndsWith("the unmapped reason is a TODO.")).ShouldBe(2);
        (await exporter.ExportAsync(new GetAgentExampleRequest { Id = 8, Number = 100 }, 1)).Outcome.ShouldBe(AgentExampleOutcome.BadRequest);
    }

    [Fact]
    public async Task VerseExport_V1_UnitRowMatchingItsHint_StaysSilent()
    {
        // v1 hints carry neither role nor morpheme: a confirmed unit link equal to its hint must not break the silence.
        var (exporter, _) = VerseExporter(VerseMap(roles: false), Range(Row(10, 101, "unit", "G9"), Row(11, 102), Row(12, 103)));

        var example = (await exporter.ExportVerseAsync(new GetAgentVerseExampleRequest { Ref = "Mk 1:6", PromptVersion = "greek-v1" }, 1)).Example!;

        example.AnswerJson.ShouldContain("""
            "links":[["g2","s2"],["g3","s3"]]
            """);
        example.Warnings.ShouldBeEmpty();
    }

    private const int Mark = 41;

    private static AgentPackageMap VerseMap(bool roles)
    {
        var map = new AgentPackageMap { Language = "greek", Mode = AgentModes.Redo, BookId = Mark, Roles = roles };
        var verse = new AgentVerseMap { Ref = "Mk 1:6", Chapter = 1, Verse = 6 };
        verse.German["g1"] = new AgentGermanMap { Id = 10, Text = "Im" };
        verse.German["g2"] = new AgentGermanMap { Id = 11, Text = "Anfang" };
        verse.German["g3"] = new AgentGermanMap { Id = 12, Text = "Gott" };
        verse.Source["s1"] = new AgentSourceMap { Id = 101 };
        verse.Source["s2"] = new AgentSourceMap { Id = 102 };
        verse.Source["s3"] = new AgentSourceMap { Id = 103 };
        verse.Hints.Add(new AgentLinkMap { G = "g1", S = "s1" });
        map.Verses["v1"] = verse;

        return map;
    }

    private static AgentRangeData Range(params AgentMappingRow[] rows) => new()
    {
        GermanWords = [new AgentGermanWordRow { Id = 10 }, new AgentGermanWordRow { Id = 11 }, new AgentGermanWordRow { Id = 12 }],
        Mappings = rows,
    };

    private static AgentMappingRow Row(int german, int source, string role = "head", string? strongs = null) =>
        new() { ElbWordId = german, StepWordId = source, CreatedByUserId = 5, Role = role, StrongsNumber = strongs };

    private static (AgentExampleExporter Exporter, FakeBuilder Builder) VerseExporter(AgentPackageMap map, AgentRangeData? data)
    {
        var repository = Substitute.For<IAgentDataRepository>();
        repository.GetRangeAsync(Mark, 1, 6, 1, 6, Arg.Any<CancellationToken>()).Returns(data ?? new AgentRangeData());
        var builder = new FakeBuilder(map);

        return (new AgentExampleExporter(new FakeReview(null), builder, repository), builder);
    }

    [Fact]
    public async Task VerseExport_WritesChangedLinks_KeepsMatchingHintsSilent_AndMarksMissingWordsTodo()
    {
        var (exporter, builder) = VerseExporter(VerseMap(roles: false), Range(Row(10, 101), Row(11, 103, "unit", "G9")));

        var result = await exporter.ExportVerseAsync(new GetAgentVerseExampleRequest { Ref = "Mk 1:6", Number = 3, Confirmed = true }, 1);

        result.Outcome.ShouldBe(AgentExampleOutcome.Ok);
        var example = result.Example!;
        example.ProposalId.ShouldBeNull();
        example.Mode.ShouldBe("redo");
        example.PromptVersion.ShouldBe("greek-v2");
        example.AnswerJson.ShouldBe("""{"packageId":"p_example3","verses":[{"v":"v1","links":[["g2","s3"]],"added":[],"lemmas":[],"parts":[],"unmapped":[["g3","TODO: reason"]]}]}""");
        example.Warnings.ShouldContain(w => w.StartsWith("g3:"));
        example.Markdown.ShouldStartWith("## Example 3: Mk 1:6\n");
        example.Markdown.ShouldNotContain("[UNCONFIRMED]");
        using var package = JsonDocument.Parse(example.PackageJson);
        package.RootElement.GetProperty("packageId").GetString().ShouldBe("p_example3");
        builder.Request!.DryRun.ShouldBeTrue();
        builder.Request.IgnoreConfirmedLinks.ShouldBeTrue();
        builder.Request.Range.BibleBookId.ShouldBe(Mark);
    }

    [Fact]
    public async Task VerseExport_V2ShapeCarriesRoleAndMorpheme_V1DoesNot()
    {
        var rows = new[] { Row(10, 101), Row(11, 103, "unit", "G9"), Row(12, 102) };

        var (v1, _) = VerseExporter(VerseMap(roles: false), Range(rows));
        var (v2, _) = VerseExporter(VerseMap(roles: true), Range(rows));

        var first = (await v1.ExportVerseAsync(new GetAgentVerseExampleRequest { Ref = "Mk 1:6", PromptVersion = "greek-v1" }, 1)).Example!;
        var second = (await v2.ExportVerseAsync(new GetAgentVerseExampleRequest { Ref = "Mk 1:6" }, 1)).Example!;

        first.AnswerJson.ShouldContain("""["g2","s3"],["g3","s2"]""");
        second.AnswerJson.ShouldContain("""["g2","s3","unit","G9"],["g3","s2"]""");
        first.Markdown.ShouldContain("## Example: Mk 1:6 [UNCONFIRMED]");
        first.PackageJson.ShouldContain("\"p_example\"");
    }

    [Fact]
    public async Task VerseExport_Errors()
    {
        var (ok, _) = VerseExporter(VerseMap(false), Range(Row(10, 101)));
        var (noText, _) = VerseExporter(VerseMap(false), null);
        var (unconfirmed, _) = VerseExporter(VerseMap(false), Range(new AgentMappingRow { ElbWordId = 10, StepWordId = 101, CreatedByUserId = 5, AuthorIsAi = true }));

        (await ok.ExportVerseAsync(new GetAgentVerseExampleRequest { Ref = "Mk 1:6-8" }, 1)).Outcome.ShouldBe(AgentExampleOutcome.BadRequest);
        (await ok.ExportVerseAsync(new GetAgentVerseExampleRequest { Ref = "Mk 1" }, 1)).Outcome.ShouldBe(AgentExampleOutcome.BadRequest);
        (await ok.ExportVerseAsync(new GetAgentVerseExampleRequest { Ref = "Quatsch 1:1" }, 1)).Outcome.ShouldBe(AgentExampleOutcome.BadRequest);
        (await ok.ExportVerseAsync(new GetAgentVerseExampleRequest { Ref = "1Mo 1:1", PromptVersion = "greek-v2" }, 1)).Outcome.ShouldBe(AgentExampleOutcome.BadRequest);
        (await ok.ExportVerseAsync(new GetAgentVerseExampleRequest { Ref = "Mk 1:6", PromptVersion = "hebrew-v2" }, 1)).Outcome.ShouldBe(AgentExampleOutcome.BadRequest);
        (await ok.ExportVerseAsync(new GetAgentVerseExampleRequest { Ref = "Mk 1:6", PromptVersion = "lemma-greek-v1" }, 1)).Outcome.ShouldBe(AgentExampleOutcome.BadRequest);
        (await ok.ExportVerseAsync(new GetAgentVerseExampleRequest { Ref = "Mk 1:6", Mode = "lemma" }, 1)).Outcome.ShouldBe(AgentExampleOutcome.BadRequest);
        (await ok.ExportVerseAsync(new GetAgentVerseExampleRequest { Ref = "Mk 1:6", Mode = "lxx-tag" }, 1)).Outcome.ShouldBe(AgentExampleOutcome.BadRequest);
        (await noText.ExportVerseAsync(new GetAgentVerseExampleRequest { Ref = "Mk 1:6" }, 1)).Outcome.ShouldBe(AgentExampleOutcome.NotFound);
        (await unconfirmed.ExportVerseAsync(new GetAgentVerseExampleRequest { Ref = "Mk 1:6" }, 1)).Outcome.ShouldBe(AgentExampleOutcome.Conflict);
    }

    private sealed class FakeReview(AgentProposalRecord? record) : IAgentReviewRepository
    {
        public Task<IReadOnlyList<AgentProposalRecord>> ListAsync(int runId, string? status, CancellationToken token = default) => throw new NotSupportedException();

        public Task<AgentProposalRecord?> GetAsync(long id, CancellationToken token = default) => Task.FromResult(record);

        public Task<bool> TryCloseAsync(long id, string status, int reviewerUserId, CancellationToken token = default) => throw new NotSupportedException();
    }

    private sealed class FakeBuilder(AgentPackageMap map) : IAgentPackageBuilder
    {
        public AgentBuildRequest? Request { get; private set; }

        public Task<GetAgentPackageResponse?> BuildAsync(AgentBuildRequest request, CancellationToken token = default)
        {
            Request = request;
            request.Maps?.Add(map);
            var response = new GetAgentPackageResponse();
            response.Packages.Add(new AgentPackageEnvelope { Package = new AgentPackageDto { PackageId = "x", Lang = "hebrew", Verses = [new AgentVerseDto { V = "v1", Ref = "1Mo 1:1" }] } });

            return Task.FromResult<GetAgentPackageResponse?>(response);
        }

        public int EstimateTokens(string text) => text.Length / 4;

        public Task<GetAgentPackageResponse?> BuildAsync(AgentRange range, AgentMode mode, int? tokenBudget, int userId, CancellationToken token = default) => throw new NotSupportedException();
    }
}
