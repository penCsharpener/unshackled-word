using UnshackledWord.Application.Features.Macula;

namespace UnshackledWord.Application.Tests.Features.Macula;

/// <summary>Roadmap 0033.5: the pure mapping of MACULA token rows to the syntax of STEP words (no database).</summary>
public class SyntaxChapterMapperTests
{
    private static SyntaxTokenRow Token(string id, int stepWordId, int refId, int position, string? head, string relation, int? morpheme = null,
        bool elided = false, string[]? referents = null, string[]? subjects = null) => new()
    {
        TokenId = id,
        StepWordId = stepWordId,
        LxxRefId = refId,
        Position = position,
        MorphemeNo = morpheme,
        HeadId = head,
        Relation = relation,
        HeadElided = elided,
        ReferentIds = referents,
        SubjectRefIds = subjects,
    };

    private static SyntaxTargetRow Target(string id, string text, int chapter, int verse, int? stepWordId = null, int? stepRefId = null, string? stepText = null) => new()
    {
        TokenId = id,
        BibleBookId = 66,
        Chapter = chapter,
        Verse = verse,
        Text = text,
        StepWordId = stepWordId,
        StepRefId = stepRefId,
        StepText = stepText,
    };

    private static SyntaxChapterRows Rows(IEnumerable<SyntaxTokenRow> tokens, IEnumerable<SyntaxTargetRow> targets) =>
        new() { Tokens = tokens.ToList(), Targets = targets.ToList() };

    [Fact]
    public void EmptyRows_GiveNoVerses()
    {
        var response = SyntaxChapterMapper.Build(66, 1, false, new SyntaxChapterRows());

        response.Verses.ShouldBeEmpty();
        response.Language.ShouldBe("greek");
        response.BibleBookId.ShouldBe(66);
        response.Chapter.ShouldBe(1);
    }

    [Fact]
    public void Hebrew_IsNamedByLanguage() =>
        SyntaxChapterMapper.Build(1, 1, true, new SyntaxChapterRows()).Language.ShouldBe("hebrew");

    [Fact]
    public void HeadInTheSameVerse_UsesStepWordAndStepText()
    {
        // Rev 1:1 the article (STEP 10) depends on theos (STEP 11): label det.
        var rows = Rows(
            [Token("t1", 10, 66001001, 1, "t2", "det"), Token("t2", 11, 66001001, 2, null, "rel")],
            [Target("t2", "θεὸς", 1, 1, 11, 66001001, "θεὸς")]);

        var word = SyntaxChapterMapper.Build(66, 1, false, rows).Verses.ShouldHaveSingleItem().Words[0];

        word.StepWordId.ShouldBe(10);
        word.Relation.ShouldBe("det");
        word.Head.ShouldNotBeNull();
        word.Head.StepWordId.ShouldBe(11);
        word.Head.Verse.ShouldBe(1);
        word.Head.Form.ShouldBe("θεὸς");
        word.HeadElided.ShouldBeNull();
    }

    [Fact]
    public void SentenceRoot_HasNoHead()
    {
        var rows = Rows([Token("t1", 1, 66001001, 1, null, "rel")], []);

        var word = SyntaxChapterMapper.Build(66, 1, false, rows).Verses[0].Words.ShouldHaveSingleItem();

        word.Head.ShouldBeNull();
        word.Referents.ShouldBeNull();
        word.SubjectRefs.ShouldBeNull();
    }

    [Fact]
    public void ReferentInAnotherChapter_ReadsReferenceFromStepWord()
    {
        // John 1:3 autou refers to logos in John 1:1; the target speaks Elberfelder counting.
        var rows = Rows(
            [Token("a", 30, 43001003, 5, "v", "o", referents: ["l"])],
            [Target("v", "ἐγένετο", 1, 3, 29, 43001003, "ἐγένετο"), Target("l", "λόγος", 1, 1, 4, 43001001, "Λόγος")]);

        var word = SyntaxChapterMapper.Build(43, 1, false, rows).Verses[0].Words.ShouldHaveSingleItem();

        var referent = word.Referents.ShouldHaveSingleItem();
        referent.StepWordId.ShouldBe(4);
        referent.BibleBookId.ShouldBe(43);
        referent.Chapter.ShouldBe(1);
        referent.Verse.ShouldBe(1);
        referent.Form.ShouldBe("Λόγος");
    }

    [Fact]
    public void UnalignedHead_KeepsMaculaReferenceAndText()
    {
        var rows = Rows(
            [Token("a", 1, 66001001, 1, "x", "adv")],
            [Target("x", "ἔδωκεν", 1, 1)]);

        var head = SyntaxChapterMapper.Build(66, 1, false, rows).Verses[0].Words[0].Head;

        head.ShouldNotBeNull();
        head.StepWordId.ShouldBeNull();
        head.Verse.ShouldBe(1);
        head.Form.ShouldBe("ἔδωκεν");
    }

    [Fact]
    public void ElidedVerb_IsFlaggedOnlyWithAHead()
    {
        var rows = Rows(
            [Token("a", 1, 66001001, 1, "p", "s", elided: true), Token("b", 2, 66001001, 2, null, "s", elided: true)],
            [Target("p", "ὁ", 1, 1, 9, 66001001, "ὁ")]);

        var words = SyntaxChapterMapper.Build(66, 1, false, rows).Verses[0].Words;

        words[0].HeadElided.ShouldBe(true);
        words[1].HeadElided.ShouldBeNull();
    }

    [Fact]
    public void Hebrew_PrefixedWord_ShowsTheStemLinkAndSkipsLinksWithinTheWord()
    {
        // בְּרֵאשִׁית: prefix (head = stem, same word) and stem (head = verb of the next word).
        var rows = Rows(
            [
                Token("m1", 1, 1001001, 1, "m2", "prep", morpheme: 1),
                Token("m2", 1, 1001001, 1, "v", "adv", morpheme: 2),
                Token("v", 2, 1001001, 2, null, "rel", morpheme: 1),
            ],
            [
                Target("m2", "רֵאשִׁית", 1, 1, 1, 1001001, "בְּרֵאשִׁית"),
                Target("v", "בָּרָא", 1, 1, 2, 1001001, "בָּרָא"),
            ]);

        var words = SyntaxChapterMapper.Build(1, 1, true, rows).Verses[0].Words;

        words.Count.ShouldBe(2);
        words[0].Relation.ShouldBe("adv");
        words[0].Head.ShouldNotBeNull();
        words[0].Head.StepWordId.ShouldBe(2);
        words[1].Relation.ShouldBe("rel");
        words[1].Head.ShouldBeNull();
    }

    [Fact]
    public void Hebrew_ConjunctionAndStem_BothLeavingTheWord_TakeTheStem()
    {
        var rows = Rows(
            [
                Token("c", 6, 1001001, 6, "n1", "conj", morpheme: 1),
                Token("s", 6, 1001001, 6, "n2", "rel", morpheme: 2),
            ],
            [
                Target("n1", "שָּׁמַיִם", 1, 1, 5, 1001001, "הַשָּׁמַיִם"),
                Target("n2", "אָרֶץ", 1, 1, 7, 1001001, "הָאָרֶץ"),
            ]);

        var word = SyntaxChapterMapper.Build(1, 1, true, rows).Verses[0].Words.ShouldHaveSingleItem();

        word.Relation.ShouldBe("rel");
        word.Head!.StepWordId.ShouldBe(7);
    }

    [Fact]
    public void Hebrew_ReferentsAreTheUnionOverMorphemes_WithoutDuplicatesOrSelf()
    {
        var rows = Rows(
            [
                Token("m1", 13, 1001011, 13, null, "rel", morpheme: 1),
                Token("m3", 13, 1001011, 13, "m1", "rel", morpheme: 3, referents: ["r", "r", "self"]),
            ],
            [
                Target("r", "זֶרַע", 1, 11, 9, 1001011, "זֶרַע"),
                Target("self", "בוֹ", 1, 11, 13, 1001011, "בוֹ"),
            ]);

        var word = SyntaxChapterMapper.Build(1, 1, true, rows).Verses[0].Words.ShouldHaveSingleItem();

        word.Referents.ShouldNotBeNull();
        word.Referents.ShouldHaveSingleItem().StepWordId.ShouldBe(9);
    }

    [Fact]
    public void ImpliedSubject_IsReturnedAsSubjectRefs()
    {
        // Gen 1:5 the second qara: subjref points to elohim.
        var rows = Rows(
            [Token("q", 45, 1001005, 6, "q1", "conj", subjects: ["e"])],
            [Target("q1", "יִּקְרָא", 1, 5, 40, 1001005, "וַיִּקְרָא"), Target("e", "אֱלֹהִים", 1, 5, 41, 1001005, "אֱלֹהִים")]);

        var word = SyntaxChapterMapper.Build(1, 1, true, rows).Verses[0].Words[0];

        word.SubjectRefs.ShouldHaveSingleItem().StepWordId.ShouldBe(41);
        word.Referents.ShouldBeNull();
    }

    [Fact]
    public void Verses_AreOrderedAndWordsFollowPosition()
    {
        var rows = Rows(
            [
                Token("c", 3, 66001002, 1, null, "rel"),
                Token("b", 2, 66001001, 2, null, "rel"),
                Token("a", 1, 66001001, 1, null, "rel"),
            ],
            []);

        var verses = SyntaxChapterMapper.Build(66, 1, false, rows).Verses;

        verses.Select(v => v.Verse).ShouldBe([1, 2]);
        verses[0].HebRefId.ShouldBe(66001001);
        verses[0].Words.Select(w => w.StepWordId).ShouldBe([1, 2]);
    }
}
