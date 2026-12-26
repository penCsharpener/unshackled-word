using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Features.Speakers.AiRun;
using static UnshackledWord.Application.Tests.Features.Speakers.AiRun.SpeakerAiRunFixtures;

namespace UnshackledWord.Application.Tests.Features.Speakers.AiRun;

public class SpeakerPackageTests
{
    private static readonly SpeakerRunPassage John841 = new(43, 8, 41, 41);

    private static List<SpeakerPackageVerse> JohnVerses() =>
    [
        Verse(43008040, "das hat Abraham nicht getan.", ("τοῦτο Ἀβραὰμ οὐκ ἐποίησεν.", Says(Jesus))),
        Verse(43008041, "Ihr tut die Werke eures Vaters. Da sprachen sie zu ihm: Wir haben einen Vater, Gott.",
            ("ὑμεῖς ποιεῖτε τὰ ἔργα τοῦ πατρὸς ὑμῶν.", Says(Jesus)),
            ("εἶπαν οὖν αὐτῷ·", Narrator),
            ("ἡμεῖς ἐκ πορνείας οὐ γεγεννήμεθα· ἕνα πατέρα ἔχομεν τὸν θεόν.¶", Open(Believers, Jesus))),
        Verse(43008042, "Jesus sprach zu ihnen:", ("Εἶπεν οὖν αὐτοῖς ὁ Ἰησοῦς·", Narrator)),
    ];

    [Fact]
    public void John_8_41_is_the_package_of_05a()
    {
        var task = SpeakerPackage.BuildTask(Input(JohnVerses(), John841))!;

        SpeakerPackage.Json([new SpeakerRequestTask("1", task)]).ShouldBe(
            """{"tasks":[{"id":"1","speakers":[{"key":"jesus","name":"Jesus","named":true},{"key":"jews-who-had-believed-jesus","name":"Juden, die Jesus geglaubt hatten","named":true},{"key":"god","name":"Gott"},{"key":"abraham","name":"Abraham"}],"answer":"11-20","verses":["""
            + """{"v":"8,40","text":"[jesus~] τοῦτο Ἀβραὰμ οὐκ ἐποίησεν.","de":"das hat Abraham nicht getan."},"""
            + """{"v":"8,41","ask":true,"text":"[jesus~] 1:ὑμεῖς 2:ποιεῖτε 3:τὰ 4:ἔργα 5:τοῦ 6:πατρὸς 7:ὑμῶν. [narrator~] 8:εἶπαν 9:οὖν 10:αὐτῷ· [?] 11:ἡμεῖς 12:ἐκ 13:πορνείας 14:οὐ 15:γεγεννήμεθα· 16:ἕνα 17:πατέρα 18:ἔχομεν 19:τὸν 20:θεόν.","de":"Ihr tut die Werke eures Vaters. Da sprachen sie zu ihm: Wir haben einen Vater, Gott."},"""
            + """{"v":"8,42","text":"[narrator~] Εἶπεν οὖν αὐτοῖς ὁ Ἰησοῦς·","de":"Jesus sprach zu ihnen:"}]}]}""");
    }

    [Fact]
    public void Samuel_17_37_loses_accents_and_section_marks()
    {
        var verse = Verse(9017037, "Und David sprach. Und Saul sprach zu David: Gehe hin, und Jehova sei mit dir!",
            ("וַיֹּאמֶר֮ דָּוִד֒", Narrator),
            ("יְהוָ֗ה אֲשֶׁ֨ר הִצִּלַ֜נִי מִיַּ֤ד הָֽאֲרִי֙ וּמִיַּ֣ד הַדֹּ֔ב ה֣וּא יַצִּילֵ֔נִי מִיַּ֥ד הַפְּלִשְׁתִּ֖י", Open(David)),
            ("הַזֶּ֑ה", Open(David)),
            ("וַיֹּ֨אמֶר שָׁא֤וּל אֶל־ דָּוִד֙", Narrator),
            ("לֵ֔ךְ וַֽיהוָ֖ה יִהְיֶ֥ה עִמָּֽךְ׃", Open(Saul)));
        verse.Words[13].Text += " ס";

        var task = SpeakerPackage.BuildTask(Input([verse], new SpeakerRunPassage(9, 17, 37, 37)))!;

        task.Answer.ShouldBe("3-14,19-22");
        task.Verses[0].Text.ShouldBe("[narrator~] 1:וַיֹּאמֶר 2:דָּוִד [?] 3:יְהוָה 4:אֲשֶׁר 5:הִצִּלַנִי 6:מִיַּד 7:הָאֲרִי 8:וּמִיַּד 9:הַדֹּב 10:הוּא 11:יַצִּילֵנִי 12:מִיַּד "
            + "13:הַפְּלִשְׁתִּי 14:הַזֶּה [narrator~] 15:וַיֹּאמֶר 16:שָׁאוּל 17:אֶל־ 18:דָּוִד [?] 19:לֵךְ 20:וַיהוָה 21:יִהְיֶה 22:עִמָּךְ׃");
    }

    [Theory]
    [InlineData("[τοῦ]", "τοῦ")]
    [InlineData("θεόν.¶", "θεόν.")]
    [InlineData("הַזֶּ֑ה פ ס", "הַזֶּה")]
    [InlineData("אֹ֣מֶר ׀", "אֹמֶר")]
    [InlineData("פ", "פ")]
    public void Clean_removes_brackets_marks_and_accents(string word, string expected) => SpeakerPackage.Clean(word).ShouldBe(expected);

    [Fact]
    public void Two_words_at_one_position_are_two_numbers()
    {
        var verse = new SpeakerPackageVerse(19003001,
            [Word(19003001, 1, "מִזְמוֹר", Open()), Word(19003001, 1, "לְדָוִד", Open(), 1)], "Ein Psalm.");

        var task = SpeakerPackage.BuildTask(Input([verse], new SpeakerRunPassage(19, 3, 1, 1)))!;

        task.Words.Select(w => (w.Number, w.Ref.Position, w.Ref.Occurrence)).ShouldBe([(1, 1, (short)0), (2, 1, (short)1)]);
    }

    [Fact]
    public void Range_never_shows_the_source_of_asked_words_but_offers_it_as_named()
    {
        var task = SpeakerPackage.BuildTask(Input(JohnVerses(), John841, SpeakerRunSelections.Range))!;

        task.Answer.ShouldBe("1-20");
        task.Verses[1].Text.ShouldStartWith("[?] 1:ὑμεῖς");
        task.Verses[1].Text.ShouldNotContain("~]");
        task.Speakers.Where(s => s.Named).Select(s => s.Key).ShouldBe(["jesus", "jews-who-had-believed-jesus"]);
    }

    [Fact]
    public void Uncertain_hides_the_source_speaker_and_lists_it_without_order_signal()
    {
        var verse = Verse(43003016, "Also hat Gott die Welt geliebt.", ("οὕτως γὰρ", Says(Jesus, God)));

        var task = SpeakerPackage.BuildTask(Input([verse], new SpeakerRunPassage(43, 3, 16, 16), SpeakerRunSelections.Uncertain))!;

        task.Verses[0].Text.ShouldBe("[?] 1:οὕτως 2:γὰρ");
        task.Speakers.Take(2).Select(s => (s.Key, s.Named)).ShouldBe([("jesus", true), ("god", true)]);
    }

    [Fact]
    public void Pending_proposals_show_as_open_in_context_and_passage()
    {
        var verses = JohnVerses();
        var pending = verses[0].Words.Concat(verses[1].Words.Take(7)).Select(SpeakerProposalRules.Ref).ToHashSet();

        var task = SpeakerPackage.BuildTask(Input(verses, John841, pending: pending, answered: pending))!;

        task.Verses[0].Text.ShouldStartWith("[open] τοῦτο");
        task.Verses[1].Text.ShouldStartWith("[open] 1:ὑμεῖς");
        task.Verses.Select(v => v.Text).ShouldAllBe(t => !t.Contains("jesus"));
    }

    [Fact]
    public void Confirmed_tags_are_marked_and_never_asked()
    {
        var verses = JohnVerses();
        foreach (var word in verses[1].Words.Skip(10))
        {
            word.HasTag = true;
            word.TagSpeakerId = TheJews;
            word.TagWordHash = UnshackledWord.Application.Features.Seed.Anchoring.SourceKey.Hash(word.Text);
        }

        SpeakerPackage.BuildTask(Input(verses, John841)).ShouldBeNull();
        SpeakerPackage.BuildTask(Input(verses, John841, SpeakerRunSelections.Range))!.Verses[1].Text.ShouldContain("[the-jews!] 11:ἡμεῖς");
    }

    [Fact]
    public void Answered_words_are_asked_again_only_on_request()
    {
        var answered = JohnVerses()[1].Words.Select(SpeakerProposalRules.Ref).ToHashSet();

        SpeakerPackage.BuildTask(Input(JohnVerses(), John841, answered: answered)).ShouldBeNull();
        SpeakerPackage.BuildTask(Input(JohnVerses(), John841, answered: answered, askAgain: true))!.Answer.ShouldBe("11-20");
    }

    [Fact]
    public void Withheld_words_show_open_and_the_named_speakers_can_be_given()
    {
        var verses = JohnVerses();
        var input = Input(verses, John841, SpeakerRunSelections.Calibration) with
        {
            Withheld = verses[0].Words.Select(SpeakerProposalRules.Ref).ToHashSet(),
            NamedSpeakerIds = [TheJews, God],
        };

        var task = SpeakerPackage.BuildTask(input)!;

        task.Verses[0].Text.ShouldStartWith("[open] ");
        task.Speakers.Where(s => s.Named).Select(s => s.Key).ShouldBe(["god", "the-jews"]);
    }

    [Fact]
    public void Matthew_22_42_offers_the_pharisees_of_the_verse_before()
    {
        List<SpeakerPackageVerse> verses =
        [
            Verse(40022041, "Als aber die Pharisäer versammelt waren, fragte sie Jesus", ("Συνηγμένων δὲ τῶν Φαρισαίων", Narrator)),
            Verse(40022042, "und sagte: Was dünket euch?", ("λέγων·", Narrator), ("τί ὑμῖν δοκεῖ", Open())),
        ];

        var task = SpeakerPackage.BuildTask(Input(verses, new SpeakerRunPassage(40, 22, 42, 42),
            counts: [new SpeakerChapterCount(40022, Jesus, 500), new SpeakerChapterCount(40012, God, 5)]))!;

        task.Speakers.Select(s => s.Key).ShouldBe(["jesus", "pharisees", "god"]);
    }

    [Fact]
    public void Candidates_fill_up_to_twelve_and_stop_at_twenty()
    {
        var speakers = Enumerable.Range(1, 40).ToDictionary(i => i, i => new SpeakerRow { Id = i, Key = $"s{i}", NameDe = $"Person {i}", ColorRank = i });
        var few = Enumerable.Range(1, 30).Select(i => new SpeakerChapterCount(1050, i, 100 - i)).ToList();

        SpeakerCandidates.Select(new SpeakerCandidateInput([], "", [1001], few, speakers)).Select(s => s.Id).ShouldBe(Enumerable.Range(1, 12));
        SpeakerCandidates.Select(new SpeakerCandidateInput([31], "", [1050], few, speakers)).Count.ShouldBe(20);
    }

    [Fact]
    public void Batches_respect_the_number_of_tasks_and_the_tokens()
    {
        var small = SpeakerPackage.BuildTask(Input(JohnVerses(), John841))!;
        var large = SpeakerPackage.BuildTask(Input([Verse(43001001, new string('a', 15_000), ("λόγος", Open()))], new SpeakerRunPassage(43, 1, 1, 1)))!;

        SpeakerPackage.Batches(Enumerable.Repeat(small, 13)).Select(b => b.Count).ShouldBe([6, 6, 1]);
        SpeakerPackage.Batches([small, large, small]).Select(b => b.Count).ShouldBe([1, 1, 1]);
        SpeakerPackage.Batches([large]).Count.ShouldBe(1);
        SpeakerPackage.EstimateTokens(large).ShouldBeGreaterThan(SpeakerPackage.MaxTokensPerRequest);
    }

    [Fact]
    public void Tokens_count_non_ascii_twice_and_output_counts_long_blocks()
    {
        SpeakerPackage.EstimateTokens("abcdefg").ShouldBe(2);
        SpeakerPackage.EstimateTokens("λόγοςab").ShouldBe(4);

        var task = SpeakerPackage.BuildTask(Input([Verse(43001001, "", (string.Join(' ', Enumerable.Repeat("λόγος", 26)), Open()))], new SpeakerRunPassage(43, 1, 1, 1)))!;
        SpeakerPackage.EstimateOutputTokens([task]).ShouldBe(20 + 15 + 140);
    }
}
