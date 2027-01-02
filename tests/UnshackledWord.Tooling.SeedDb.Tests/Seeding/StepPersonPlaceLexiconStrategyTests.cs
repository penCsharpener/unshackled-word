using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Abstractions.Step;
using UnshackledWord.Domain.Models.Dbo.Step;
using UnshackledWord.Seeding.StepBible.LexiconParser;

namespace UnshackledWord.Tooling.SeedDb.Tests.Seeding;

public class StepPersonPlaceLexiconStrategyTests
{
    private readonly IFileService _files = Substitute.For<IFileService>();
    private readonly IStepPersonPlaceRepository _repo = Substitute.For<IStepPersonPlaceRepository>();

    private StepPersonPlaceLexiconStrategy Sut(params string[] lines)
    {
        _files.ReadLinesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(lines.ToAsyncEnumerable());
        return new(_files, _repo, NullLogger<StepPersonPlaceLexiconStrategy>.Instance);
    }

    private static string Row(params string[] cells) => string.Join('\t', cells) + "\t\t\t";

    [Fact]
    public async Task Reads_person_and_place_records_and_leaves_out_headers_and_excluded_ones()
    {
        StepPersonLexiconDbo[] persons = [];
        StepPersonLexiconRelationsDbo[] relations = [];
        StepPlaceLexiconDbo[] places = [];
        StepNameFormDbo[] forms = [];
        await _repo.BulkInsertAsync(Arg.Do<StepNameFormDbo[]>(x => forms = x), Arg.Any<CancellationToken>());
        await _repo.BulkInsertAsync(Arg.Do<StepPersonLexiconDbo[]>(x => persons = x), Arg.Any<CancellationToken>());
        await _repo.BulkInsertAsync(Arg.Do<StepPersonLexiconRelationsDbo[]>(x => relations = x), Arg.Any<CancellationToken>());
        await _repo.BulkInsertAsync(Arg.Do<StepPlaceLexiconDbo[]>(x => places = x), Arg.Any<CancellationToken>());

        await Sut(
            "$==========PERSON(s)",
            Row("UnifiedName=uStrong", "Description"),
            Row("$========== PERSON(s)"),
            Row("Aaron@Exo.4.14-Heb=H0175", "High Priest", "Amram@Exo.6.18-1Ch + Jochebed@Exo.6.20-Num", "Moses@Exo.2.10-Rev", "", "", "Tribe of Levi", "#A priest.", "Male"),
            Row("– Named", "Aaron@Exo.4.14-Heb", "H0175«H0175=אַהֲרֹן", "Aaron", "Exo.4.14; Exo.4.27"),
            Row("– Greek", "Aaron@Exo.4.14-Heb", "G0002«G0002=Ἀαρών", "Aaron", "Luk.1.5"),
            Row("– Group", "Aaron@Exo.4.14-Heb", "H0176«H0176=x", "Aaronites", "1Ch.12.27"),
            "@Briefest= High Priest",
            "@Brief= Moses' brother",
            Row("$========== PLACE"),
            Row("Abana@2Ki.5.12=H0071", "Abana", "", "", "https://maps", "https://palopenmaps", ">", "#A river.", "Place"),
            "@Brief= A river of Damascus.",
            Row("$========== EXCLUDED OTHER"),
            Row("Skipped@Gen.1.1=H0000")).SaveToDatabase("tipnr.txt", TestContext.Current.CancellationToken);

        var aaron = persons.ShouldHaveSingleItem();
        aaron.ShouldSatisfyAllConditions(
            a => a.Name.ShouldBe("Aaron"),
            a => a.Strongs.ShouldBe("H0175"),
            a => a.OriginalSpelling.ShouldBe("אַהֲרֹן"),
            a => a.Brief.ShouldBe("Moses' brother"),
            a => a.Gender.ShouldBe("Male"));
        relations.Select(r => r.Name).ShouldBe(["Amram", "Jochebed", "Moses"]);
        forms.Select(f => (f.Kind, f.Strongs)).ShouldBe([("person", "H0175"), ("person", "G0002")]);
        places.ShouldHaveSingleItem().Brief.ShouldBe("A river of Damascus.");
    }

    [Fact]
    public async Task A_file_without_any_record_is_an_error() =>
        await Should.ThrowAsync<InvalidOperationException>(() => Sut("changed format").SaveToDatabase("tipnr.txt", TestContext.Current.CancellationToken));
}
