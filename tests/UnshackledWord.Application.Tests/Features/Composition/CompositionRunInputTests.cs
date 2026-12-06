using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Domain.Models.Dbo.Composition;

namespace UnshackledWord.Application.Tests.Features.Composition;

/// <summary>Roadmap 0034.9: rank selection, proper names and the pure input builder of the agent mode <c>composition</c>.</summary>
public class CompositionRunInputTests
{
    private const int Greek = CompositionLanguage.Greek;
    private const int Hebrew = CompositionLanguage.Hebrew;

    private static CompositionLexiconEntry Lex(string key, string word, string? gloss = null, string? morph = null, int language = Greek) =>
        new(key, language, word, null, gloss, morph);

    private static readonly CompositionLexiconIndex Index = new(
    [
        Lex("G0094", "ἄδικος", "unjust", "G:A"),
        Lex("G1342", "δίκαιος", "just", "G:A"),
        Lex("G1537", "ἐκ", "out from", "G:PREP"),
        Lex("G1607", "ἐκπορεύομαι", "to go out", "G:V"),
        Lex("G4198", "πορεύομαι", "to go", "G:V"),
        Lex("G3624G", "οἶκος", "house", "G:N-M"),
        Lex("G3624H", "οἶκος", "household", "G:N-M"),
        Lex("G5000", "ὀικοδομέω", "to build", "G:V"),
        Lex("H0094", "אָגוּר", "Agur", "N:N-M-P", Hebrew),
        Lex("H5467", "סָדוֹם", "Sodom", "N:N--L", Hebrew),
    ]);

    [Theory]
    [InlineData("N:N-M-P", true)]
    [InlineData("N:N-F-P", true)]
    [InlineData("N:N--PG", true)]
    [InlineData("N:N--L", true)]
    [InlineData("N:N--LG", true)]
    [InlineData("N:N-M-T", true)]
    [InlineData("G:N-PRI", true)]
    [InlineData("G:N-M", false)]
    [InlineData("G:V", false)]
    [InlineData("H:V", false)]
    [InlineData("N:N", false)]
    [InlineData("G:PREP", false)]
    [InlineData(null, false)]
    public void ProperName_FollowsTheStepCodes(string? morphology, bool expected) =>
        CompositionProperName.Is(morphology).ShouldBe(expected);

    private static CompositionSelectable Sel(string key, bool proper = false, long? priority = null, params CompositionCheckRef[] checks) =>
        new(key, Greek, proper, checks, priority);

    [Fact]
    public void Rank_SkipsProperNames_AndDoesNotShiftWhenEntriesGetChecked()
    {
        var unchecked1 = new[] { Sel("G0001"), Sel("G0002", proper: true), Sel("G0003"), Sel("G0004") };
        var checked1 = new[] { Sel("G0001", checks: new CompositionCheckRef("confirmed", "text-parse")), Sel("G0002", proper: true), Sel("G0003"), Sel("G0004") };

        CompositionBatchOrder.Rank(unchecked1, Greek).Select(r => (r.Rank, r.Entry.Key)).ShouldBe([(1, "G0001"), (2, "G0003"), (3, "G0004")]);
        CompositionBatchOrder.Rank(checked1, Greek).Select(r => (r.Rank, r.Entry.Key)).ShouldBe([(1, "G0001"), (2, "G0003"), (3, "G0004")]);
    }

    [Fact]
    public void Select_TakesTheRankRange_OnlyUncheckedEntries_AndCutsToTheLimit()
    {
        var entries = new[]
        {
            Sel("G0001", checks: new CompositionCheckRef("confirmed", "text-parse")),
            Sel("G0002"),
            Sel("G0003", checks: new CompositionCheckRef("proposed", "ai")),
            Sel("G0004"),
            Sel("G0005"),
            Sel("G0006"),
        };

        CompositionBatchOrder.Select(entries, Greek, 1, 5, 100, false).Select(r => r.Entry.Key).ShouldBe(["G0002", "G0004", "G0005"]);
        CompositionBatchOrder.Select(entries, Greek, 2, null, 2, false).Select(r => (r.Rank, r.Entry.Key)).ShouldBe([(2, "G0002"), (4, "G0004")]);
        CompositionBatchOrder.Select(entries, Greek, 1, 3, 100, true).Select(r => r.Entry.Key).ShouldBe(["G0001", "G0002", "G0003"]);
    }

    [Fact]
    public void Select_NeverTakesAHumanSet_EvenWithTheOption()
    {
        var entries = new[] { Sel("G0001", checks: new CompositionCheckRef("confirmed", "human")), Sel("G0002", checks: new CompositionCheckRef("confirmed", "ai")) };

        CompositionBatchOrder.Select(entries, Greek, 1, null, 10, true).Select(r => r.Entry.Key).ShouldBe(["G0002"]);
        CompositionBatchOrder.Select(entries, Greek, 1, null, 10, false).ShouldBeEmpty();
    }

    [Fact]
    public void Select_FollowsThePrioritySeam()
    {
        var entries = new[] { Sel("G0001", priority: 30), Sel("G0002", priority: 10), Sel("G0003") };

        CompositionBatchOrder.Select(entries, Greek, 1, null, 10, false).Select(r => (r.Rank, r.Entry.Key)).ShouldBe([(1, "G0002"), (2, "G0001"), (3, "G0003")]);
    }

    [Fact]
    public void Build_MapsAUniqueStrongsNumberToItsKey_AndMakesItACandidate()
    {
        var input = CompositionInputBuilder.Build(Lex("G1607", "ἐκπορεύομαι", "to go out", "G:V"), "<b>lex</b> text", new CompositionDictionaryText("from G1537 and G4198", "to go forth"), null, null, Index);

        input.Derivation.ShouldBe("from G1537 and G4198");
        input.StrongsDef.ShouldBe("to go forth");
        input.Lexicon.ShouldBe("<b>lex</b> text");
        input.Candidates!.Select(c => c.Key).Take(2).ShouldBe(["G1537", "G4198"]);
        input.Candidates!.Take(2).Select(c => c.Why).ShouldAllBe(w => w == CompositionCandidateWhy.StrongsNumber);
        input.Parse.ShouldBeNull();
        input.Siblings.ShouldBeNull(); // root siblings are 0034.10
    }

    [Fact]
    public void Build_AnAmbiguousNumber_BecomesAnAmbiguityNotAGuess()
    {
        var input = CompositionInputBuilder.Build(Lex("G5000", "ὀικοδομέω", null, "G:V"), null, new CompositionDictionaryText("from G3624 and a derivative of G1137", null), null, null, Index);

        input.Derivation.ShouldBe("from G3624 and a derivative of G1137");
        var ambiguity = input.Parse!.Ambiguities!.ShouldHaveSingleItem();
        ambiguity.Reference.ShouldBe("G3624");
        ambiguity.Candidates.Select(c => c.Key).ShouldBe(["G3624G", "G3624H"]);
        ambiguity.Candidates.Select(c => c.Extra).ShouldBe(["G", "H"]);
        input.Parse.Reason.ShouldBe("ambiguous");
        input.AllowedKeys.ShouldBe(new[] { "G3624G", "G3624H" }, ignoreOrder: true);
    }

    [Fact]
    public void Build_AddsVocabRootsGreekPrepositionsAndSpellingParts_WithoutDuplicatesOrTheEntryItself()
    {
        var input = CompositionInputBuilder.Build(
            Lex("G1607", "ἐκπορεύομαι", null, "G:V"),
            null,
            null,
            new CompositionVocabHint("G4198", ["G1537"], null),
            null,
            Index);

        var candidates = input.Candidates!;
        candidates.Select(c => c.Key).ShouldBe(["G1537", "G4198"]);
        candidates[0].Why.ShouldBe(CompositionCandidateWhy.VocabRoot);
        candidates.ShouldNotContain(c => c.Key == "G1607");
    }

    [Fact]
    public void Build_APrepositionPrefix_IsACandidateEvenWithoutVocabRoots()
    {
        var input = CompositionInputBuilder.Build(Lex("G1607", "ἐκπορεύομαι", null, "G:V"), null, null, null, null, Index);

        input.Candidates!.Select(c => (c.Key, c.Why)).ShouldContain(("G1537", CompositionCandidateWhy.Preposition));
    }

    [Fact]
    public void Build_UnknownKeysOfTheVocabHint_AreDropped()
    {
        var input = CompositionInputBuilder.Build(Lex("G1607", "ἐκπορεύομαι", null, "G:V"), null, null, new CompositionVocabHint("G9999", ["G8888"], "G7777"), null, Index);

        input.Candidates!.Select(c => c.Key).ShouldNotContain("G9999");
        input.Candidates!.Select(c => c.Key).ShouldNotContain("G8888");
        input.Candidates!.Select(c => c.Key).ShouldNotContain("G7777");
    }

    [Fact]
    public void Build_HebrewReferencesFromAGreekEntry_AreCandidatesToo()
    {
        var input = CompositionInputBuilder.Build(Lex("G4670", "Σόδομα", null, "N:N--L"), null, new CompositionDictionaryText("of Hebrew origin (H5467)", null), null, null, Index);

        input.Candidates!.Select(c => c.Key).ShouldBe(["H5467"]);
        input.Derivation.ShouldBe("of Hebrew origin (H5467)");
    }

    [Fact]
    public void Existing_IsBuiltFromTheConfirmedRowsOnly()
    {
        var check = new StrongsCompositionCheckDbo { Key = "G0094", Status = "confirmed", Outcome = "links", Source = "text-parse" };
        var links = new[]
        {
            new StrongsCompositionLinkDbo { ParentKey = "G0094", Position = 2, ComponentKey = "G1342", Kind = "stem", Status = "confirmed" },
            new StrongsCompositionLinkDbo { ParentKey = "G0094", Position = 1, ComponentForm = "ἀ-", Kind = "prefix", Status = "confirmed" },
        };

        var existing = CompositionInputBuilder.ExistingOf(check, links)!;

        existing.Source.ShouldBe("text-parse");
        existing.Parts.Select(p => (p.Kind, p.ComponentKey ?? p.ComponentForm)).ShouldBe([("prefix", "ἀ-"), ("stem", "G1342")]);
        CompositionInputBuilder.ExistingOf(null, links).ShouldBeNull();
    }

    [Theory]
    [InlineData("G3624G", "G")]
    [InlineData("H1254A", "A")]
    [InlineData("G0094", null)]
    public void ExtraOf_IsTheStepLetter(string key, string? expected) => CompositionInputBuilder.ExtraOf(key).ShouldBe(expected);
}
