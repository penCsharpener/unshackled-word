using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Application.Features.StrongsGerman;
using UnshackledWord.Domain.Models.Dbo.StrongsGerman;
using UnshackledWord.Domain.Models.Study;

namespace UnshackledWord.Application.Tests.Features.StrongsGerman;

/// <summary>Roadmap 0036: what the Strong's summary sends of the English and German texts; the public sees approved German only, maintainers also proposals.</summary>
public class StrongsGermanTextViewTests
{
    private const string English = "to create";

    private static StrongsGermanTextDbo Row(string status, string text = "erschaffen", string source = "ai", string? hash = null, string key = "H1254A", string kind = "lexicon") =>
        new() { Key = key, Kind = kind, Status = status, Text = text, Source = source, SourceHash = hash };

    [Fact]
    public void NoGerman_EnglishOnly()
    {
        var r = StrongsGermanTextView.Build(English, English, false, null, null, includeProposals: true)!;

        r.English.ShouldBe(English);
        r.German.ShouldBeNull();
        r.GermanStatus.ShouldBeNull();
        r.EnglishTruncated.ShouldBeNull();
        r.ProposalPending.ShouldBeNull();
    }

    [Fact]
    public void Approved_IsSentToEverybody_WithTheEnglish()
    {
        var r = StrongsGermanTextView.Build(English, English, true, Row("approved", source: "human"), null, includeProposals: false)!;

        r.German.ShouldBe("erschaffen");
        r.GermanStatus.ShouldBe("approved");
        r.GermanSource.ShouldBe("human");
        r.English.ShouldBe(English);
        r.EnglishTruncated.ShouldBe(true);
    }

    [Fact]
    public void Proposal_IsHiddenFromThePublic_AndShownToMaintainers()
    {
        var proposal = Row("proposed", "schaffen");

        var pub = StrongsGermanTextView.Build(English, English, false, null, proposal, includeProposals: false)!;
        pub.German.ShouldBeNull();
        pub.GermanStatus.ShouldBeNull();

        var maintainer = StrongsGermanTextView.Build(English, English, false, null, proposal, includeProposals: true)!;
        maintainer.German.ShouldBe("schaffen");
        maintainer.GermanStatus.ShouldBe("proposed");
        maintainer.GermanSource.ShouldBe("ai");
    }

    [Fact]
    public void ApprovedWins_AndMaintainersSeeThatAProposalWaits()
    {
        var approved = Row("approved");
        var proposal = Row("proposed", "schaffen");

        var maintainer = StrongsGermanTextView.Build(English, English, false, approved, proposal, includeProposals: true)!;
        maintainer.German.ShouldBe("erschaffen");
        maintainer.ProposalPending.ShouldBe(true);
        maintainer.ProposedGerman.ShouldBe("schaffen");

        var reader = StrongsGermanTextView.Build(English, English, false, approved, proposal, includeProposals: false)!;
        reader.ProposalPending.ShouldBeNull();
        reader.ProposedGerman.ShouldBeNull();
    }

    [Fact]
    public void Outdated_WhenTheEnglishChangedSinceTheTranslation()
    {
        var current = StrongsGermanText.HashSource(English);

        StrongsGermanTextView.Build(English, English, false, Row("approved", hash: current), null, false)!.GermanOutdated.ShouldBeNull();
        StrongsGermanTextView.Build(English, English, false, Row("approved", hash: StrongsGermanText.HashSource("old")), null, false)!.GermanOutdated.ShouldBe(true);
        StrongsGermanTextView.Build(English, English, false, Row("approved", hash: null), null, false)!.GermanOutdated.ShouldBeNull();
    }

    [Fact]
    public void NothingToShow_IsNull()
    {
        StrongsGermanTextView.Build(null, null, false, null, Row("proposed"), includeProposals: false).ShouldBeNull();
        StrongsGermanTextView.Build(" ", " ", false, null, null, includeProposals: true).ShouldBeNull();
    }

    [Fact]
    public void GermanWithoutEnglish_IsStillShown()
    {
        var r = StrongsGermanTextView.Build(null, null, false, Row("approved"), null, false)!;

        r.English.ShouldBeNull();
        r.German.ShouldBe("erschaffen");
    }

    [Fact]
    public void Lexicon_UsesTheEntryKey_AndKeepsTheLines()
    {
        var entry = new LexiconEntry { LanguageId = 0, Number = 1254, Extra = "A", OriginalWord = "בָּרָא", Transliteration = "ba.ra", Gloss = "to create", Lexicon = "1) to create<br>1a) (Qal)" };
        var rows = new[] { Row("approved", key: "H1254A"), Row("approved", "falsch", key: "H1254B") };

        var r = StrongsGermanTextView.BuildLexicon(entry, rows, false)!;

        r.Key.ShouldBe("H1254A");
        r.English.ShouldBe("1) to create\n1a) (Qal)");
        r.German.ShouldBe("erschaffen");
    }

    [Fact]
    public void Dictionary_HasOneBlockPerPart_AndIsNullWithoutAnyText()
    {
        var entry = new StrongsDictionaryEntry("H1254", "בָּרָא", "bârâʼ", "a primitive root;", " (absolutely) to create ", null);
        var rows = new[] { Row("approved", "eine Grundwurzel;", key: "H1254", kind: "derivation") };

        var r = StrongsGermanTextView.BuildDictionary(entry, rows, false)!;

        r.Key.ShouldBe("H1254");
        r.Derivation!.German.ShouldBe("eine Grundwurzel;");
        r.StrongsDef!.English.ShouldBe("(absolutely) to create");
        r.StrongsDef.German.ShouldBeNull();
        r.KjvDef.ShouldBeNull();
        r.Derivation.Key.ShouldBeNull();

        StrongsGermanTextView.BuildDictionary(new StrongsDictionaryEntry("H9999", "", null, null, null, null), [], true).ShouldBeNull();
    }
}
