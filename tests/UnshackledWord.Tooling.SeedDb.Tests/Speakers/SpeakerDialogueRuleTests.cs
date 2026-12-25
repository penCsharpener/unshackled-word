using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Seeding.Speakers;

namespace UnshackledWord.Tooling.SeedDb.Tests.Speakers;

public class SpeakerDialogueRuleTests
{
    private const int Jesus = 1;
    private const int God = 2;
    private const int Woman = 3;
    private const int Jews = 4;
    private const int Angel = 5;
    private const int David = 6;
    private const int Saul = 7;
    private const int Priests = 8;
    private const int Elders = 9;
    private const int King = 10;

    private static readonly Dictionary<string, int> Ids = new()
    {
        ["Jesus"] = Jesus,
        ["God"] = God,
        ["woman, Samaritan"] = Woman,
        ["Jews, the"] = Jews,
        ["Yahweh's angel"] = Angel,
        ["David"] = David,
        ["Saul"] = Saul,
        ["chief priests"] = Priests,
        ["elders"] = Elders,
        ["Ahab, king of Israel"] = King,
    };

    private static readonly SpeakerVerse Verse = new(43, 4, 9);
    private static readonly SpeakerVerse Next = new(43, 4, 10);

    private static GlyssenLine Line(string character, SpeakerVerse? verse = null, string type = "Dialogue", string casting = "") =>
        new(verse ?? Verse, character, type, casting);

    private static SpeakerSpeech Speech(string speaker, string label, params SpeakerVerse[] verses)
    {
        var span = new SpeakerSpan("k", speaker, "", "a", "b", Verse, Verse, Verse, Verse, label);
        return new SpeakerSpeech(verses.Length == 0 ? [Verse] : verses, new SpeakerMark(Ids.GetValueOrDefault(speaker), [], span));
    }

    private static List<SpeakerDecision> Decide(IReadOnlyList<GlyssenLine> glyssen, params SpeakerSpeech[] speeches) =>
        new SpeakerDialogueRule(glyssen, Ids).Decide(speeches);

    private static readonly GlyssenLine[] JesusAndWoman = [Line("Jesus"), Line("woman, Samaritan")];

    [Fact]
    public void A_verse_with_one_speaker_keeps_the_span() =>
        Decide([Line("Jesus"), Line("God", type: "Alternate"), Line("David", type: "Quotation")], Speech("Jesus", "David"))
            .Single().ShouldSatisfyAllConditions(d => d.SpeakerId.ShouldBe(Jesus), d => d.Outcome.ShouldBe(SpeakerSpeechOutcome.Kept));

    [Fact]
    public void In_a_dialogue_verse_the_referent_replaces_the_speaker_of_the_span()
    {
        var decision = Decide(JesusAndWoman, Speech("Jesus", "woman")).Single();

        (decision.SpeakerId, decision.Outcome).ShouldBe((Woman, SpeakerSpeechOutcome.Corrected));
    }

    [Theory]
    [InlineData("")]
    [InlineData("people")]
    [InlineData("word of")]
    public void A_referent_that_names_no_candidate_leaves_the_speech_open(string label)
    {
        var decision = Decide(JesusAndWoman, Speech("Jesus", label)).Single();

        decision.SpeakerId.ShouldBeNull();
        decision.AltSpeakerIds.ShouldBe([Jesus, Woman]);
        decision.Outcome.ShouldBe(SpeakerSpeechOutcome.Opened);
    }

    [Theory]
    [InlineData("Christ Jesus", "Jesus", "woman, Samaritan", Jesus)]
    [InlineData("Jews (the Jewish people)", "Jesus", "Jews, the", Jews)]
    [InlineData("Yahweh", "David", "God", God)]
    [InlineData("the.angel", "David", "Yahweh's angel", Angel)]
    public void The_label_is_compared_by_the_words_that_name_somebody(string label, string first, string second, int expected) =>
        Decide([Line(first), Line(second)], Speech(first, label)).Single().SpeakerId.ShouldBe(expected);

    [Fact]
    public void A_general_word_does_not_match_a_longer_name() =>
        // "king" is not every king, "high priest" is not the chief priests
        Decide([Line("Ahab, king of Israel"), Line("chief priests")], Speech("chief priests", "king"), Speech("chief priests", "high priest", Next))
            [0].SpeakerId.ShouldBeNull();

    [Fact]
    public void One_candidate_in_every_verse_of_a_long_speech_is_the_speaker() =>
        Decide([Line("Jesus"), Line("woman, Samaritan"), Line("Jesus", Next)], Speech("woman, Samaritan", "", Verse, Next))
            .Single().SpeakerId.ShouldBe(Jesus);

    [Fact]
    public void A_referent_naming_several_candidates_is_a_joint_speech_of_them()
    {
        var decision = Decide([Line("chief priests"), Line("elders")], Speech("chief priests", "Jewish chief priests,Jewish elders")).Single();

        decision.SpeakerId.ShouldBe(Priests);
        decision.AltSpeakerIds.ShouldBe([Elders]);
    }

    [Fact]
    public void Two_speeches_with_the_same_referent_among_two_candidates_are_both_opened() =>
        // 1 Samuel 17:37 names David for both
        Decide([Line("David"), Line("Saul")], Speech("Saul", "David"), Speech("David", "David"))
            .ShouldAllBe(d => d.SpeakerId == null);

    [Fact]
    public void A_third_speech_of_the_other_speaker_lets_the_same_referent_stand() =>
        Decide([Line("David"), Line("Saul")], Speech("Saul", "David"), Speech("David", "Saul"), Speech("David", "David"))
            .Select(d => d.SpeakerId).ShouldBe([David, Saul, David]);

    [Fact]
    public void Beside_an_unresolved_speech_the_referent_needs_the_agreement_of_the_span()
    {
        var disagreeing = Decide([Line("David"), Line("Saul")], Speech("David", "man"), Speech("David", "Saul"));
        var agreeing = Decide([Line("David"), Line("Saul")], Speech("David", "man"), Speech("Saul", "Saul"));

        disagreeing[1].SpeakerId.ShouldBeNull();
        agreeing[1].SpeakerId.ShouldBe(Saul);
    }

    [Fact]
    public void A_speech_without_referent_keeps_its_speaker_when_the_other_speech_of_the_verse_is_the_other_candidate()
    {
        var agreeing = Decide(JesusAndWoman, Speech("woman, Samaritan", ""), Speech("Jesus", "Christ Jesus"));
        var disagreeing = Decide(JesusAndWoman, Speech("Jesus", ""), Speech("Jesus", "Christ Jesus"));

        agreeing[0].SpeakerId.ShouldBe(Woman);
        disagreeing[0].SpeakerId.ShouldBeNull();
    }

    [Fact]
    public void The_character_replaces_the_casting_hint()
    {
        var decision = Decide([Line("Yahweh's angel", casting: "Jesus")], Speech("Jesus", "angel of")).Single();

        (decision.SpeakerId, decision.Outcome).ShouldBe((Angel, SpeakerSpeechOutcome.Corrected));
    }

    [Fact]
    public void A_name_the_verse_lists_itself_is_no_casting_hint() =>
        Decide([Line("Jesus"), Line("Yahweh's angel", casting: "Jesus")], Speech("Jesus", "Christ Jesus")).Single().SpeakerId.ShouldBe(Jesus);

    [Theory]
    [InlineData("people", null)]
    [InlineData("David", David)]
    [InlineData("", David)]
    public void A_doubtful_verse_is_opened_when_the_referent_contradicts_the_span(string label, int? expected) =>
        Decide([Line("David"), Line("Needs Review"), Line("Saul", type: "Alternate")], Speech("David", label)).Single().SpeakerId.ShouldBe(expected);

    [Fact]
    public void An_opened_speech_is_not_filled_and_Jesus_never_speaks_in_the_Old_Testament()
    {
        var verse = new SpeakerVerse(1, 1, 1);
        var other = new SpeakerVerse(1, 1, 2);
        SpeakerWord[] words = [new(verse, "אמר", 2, null), new(other, "דבר", 2, new SpeakerMark(Jesus, []))];
        SpeakerStepWord[] step = [new(1, 1001001, 1, 0, 1, 1, "אמר"), new(2, 1001002, 1, 0, 1, 2, "דבר")];

        var rows = SpeakerAssigner.AssignBook(1, words, step, new Dictionary<SpeakerVerse, int> { [verse] = Jesus }, new SpeakerDialogueRule([], Ids)).Rows;

        rows.Select(r => (r.SpeakerId, r.Origin)).ShouldBe([(null, SpeakerOrigins.Open), (null, SpeakerOrigins.Open)]);
    }
}
