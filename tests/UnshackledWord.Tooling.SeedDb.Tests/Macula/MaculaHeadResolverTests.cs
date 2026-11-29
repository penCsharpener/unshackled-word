using System.Text;
using UnshackledWord.Application.Features.Macula;
using UnshackledWord.Seeding.Macula;

namespace UnshackledWord.Tooling.SeedDb.Tests.Macula;

/// <summary>
/// Roadmap 0033.4: heads and labels derived from MACULA phrase trees. The fixtures are the real trees of 3 John 1:1, Rev 1:1 (cut after the
/// first clause), John 1:3 and Gen 1:1, reduced to the attributes the resolver reads and checked by hand against the Greek and Hebrew text.
/// </summary>
public class MaculaHeadResolverTests
{
    private const string ThreeJohn11 = """
        <Node Cat="S" Head="0">
          <Node Cat="CL" Rule="S-IO" Head="0" ClType="VerbElided">
            <Node Cat="S" Rule="Np2S" Head="0">
              <Node Cat="np" Rule="DetAdj" Head="1">
                <Node Cat="det" xml:id="n64001001001">Ὁ</Node>
                <Node Cat="adjp" Rule="Adj2Adjp" Head="0">
                  <Node Cat="adj" xml:id="n64001001002">πρεσβύτερος</Node>
                </Node>
              </Node>
            </Node>
            <Node Cat="IO" Rule="Np2IO" Head="0">
              <Node Cat="np" Rule="NP-CL" Head="0">
                <Node Cat="np" Rule="NPDetAdj" Head="0">
                  <Node Cat="np" Rule="N2NP" Head="0">
                    <Node Cat="noun" xml:id="n64001001003">Γαΐῳ</Node>
                  </Node>
                  <Node Cat="np" Rule="DetAdj" Head="1">
                    <Node Cat="det" xml:id="n64001001004">τῷ</Node>
                    <Node Cat="adjp" Rule="Adj2Adjp" Head="0">
                      <Node Cat="adj" xml:id="n64001001005">ἀγαπητῷ,</Node>
                    </Node>
                  </Node>
                </Node>
                <Node Cat="CL" Rule="O-S-V-ADV" Head="2">
                  <Node Cat="O" Rule="Np2O" Head="0">
                    <Node Cat="np" Rule="Pron2NP" Head="0">
                      <Node Cat="pron" xml:id="n64001001006">ὃν</Node>
                    </Node>
                  </Node>
                  <Node Cat="S" Rule="Np2S" Head="0">
                    <Node Cat="np" Rule="Pron2NP" Head="0">
                      <Node Cat="pron" xml:id="n64001001007">ἐγὼ</Node>
                    </Node>
                  </Node>
                  <Node Cat="V" Rule="Vp2V" Head="0">
                    <Node Cat="vp" Rule="V2VP" Head="0">
                      <Node Cat="verb" xml:id="n64001001008">ἀγαπῶ</Node>
                    </Node>
                  </Node>
                  <Node Cat="ADV" Rule="pp2ADV" Head="0">
                    <Node Cat="pp" Rule="PrepNp" Head="1">
                      <Node Cat="prep" xml:id="n64001001009">ἐν</Node>
                      <Node Cat="np" Rule="N2NP" Head="0">
                        <Node Cat="noun" xml:id="n64001001010">ἀληθείᾳ.</Node>
                      </Node>
                    </Node>
                  </Node>
                </Node>
              </Node>
            </Node>
          </Node>
        </Node>
        """;

    private const string Rev11 = """
        <Node Cat="S" Head="0">
          <Node Cat="CL" Rule="P2CL" Head="0" ClType="Verbless">
            <Node Cat="P" Rule="Np2P" Head="0">
              <Node Cat="np" Rule="NP-CL" Head="0">
                <Node Cat="np" Rule="NPofNP" Head="0">
                  <Node Cat="np" Rule="N2NP" Head="0">
                    <Node Cat="noun" xml:id="n66001001001">Ἀποκάλυψις</Node>
                  </Node>
                  <Node Cat="np" Rule="Np-Appos" Head="0">
                    <Node Cat="np" Rule="N2NP" Head="0">
                      <Node Cat="noun" xml:id="n66001001002">Ἰησοῦ</Node>
                    </Node>
                    <Node Cat="np" Rule="N2NP" Head="0">
                      <Node Cat="noun" xml:id="n66001001003">Χριστοῦ,</Node>
                    </Node>
                  </Node>
                </Node>
                <Node Cat="CL" Rule="CLaCL" Head="0">
                  <Node Cat="CL" Rule="O-V-IO-S-ADV" Head="1">
                    <Node Cat="O" Rule="Np2O" Head="0">
                      <Node Cat="np" Rule="Pron2NP" Head="0">
                        <Node Cat="pron" xml:id="n66001001004">ἣν</Node>
                      </Node>
                    </Node>
                    <Node Cat="V" Rule="Vp2V" Head="0">
                      <Node Cat="vp" Rule="V2VP" Head="0">
                        <Node Cat="verb" xml:id="n66001001005">ἔδωκεν</Node>
                      </Node>
                    </Node>
                    <Node Cat="IO" Rule="Np2IO" Head="0">
                      <Node Cat="np" Rule="Pron2NP" Head="0">
                        <Node Cat="pron" xml:id="n66001001006">αὐτῷ</Node>
                      </Node>
                    </Node>
                    <Node Cat="S" Rule="Np2S" Head="0">
                      <Node Cat="np" Rule="DetNP" Head="1">
                        <Node Cat="det" xml:id="n66001001007">ὁ</Node>
                        <Node Cat="np" Rule="N2NP" Head="0">
                          <Node Cat="noun" xml:id="n66001001008">Θεός,</Node>
                        </Node>
                      </Node>
                    </Node>
                  </Node>
                </Node>
              </Node>
            </Node>
          </Node>
        </Node>
        """;

    private const string John13 = """
        <Node Cat="S" Head="0">
          <Node Cat="CL" Rule="CLaCL" Head="0">
            <Node Cat="CL" Rule="S-ADV-V" Head="2">
              <Node Cat="S" Rule="Np2S" Head="0">
                <Node Cat="np" Rule="Adj2NP" Head="0">
                  <Node Cat="adjp" Rule="Adj2Adjp" Head="0">
                    <Node Cat="adj" xml:id="n43001003001">πάντα</Node>
                  </Node>
                </Node>
              </Node>
              <Node Cat="ADV" Rule="pp2ADV" Head="0">
                <Node Cat="pp" Rule="PrepNp" Head="1">
                  <Node Cat="prep" xml:id="n43001003002">δι’</Node>
                  <Node Cat="np" Rule="Pron2NP" Head="0">
                    <Node Cat="pron" xml:id="n43001003003">αὐτοῦ</Node>
                  </Node>
                </Node>
              </Node>
              <Node Cat="V" Rule="Vp2V" Head="0">
                <Node Cat="vp" Rule="V2VP" Head="0">
                  <Node Cat="verb" xml:id="n43001003004">ἐγένετο,</Node>
                </Node>
              </Node>
            </Node>
            <Node Cat="conj" xml:id="n43001003005">καὶ</Node>
            <Node Cat="CL" Rule="ADV-V-ADV-S" Head="1">
              <Node Cat="ADV" Rule="pp2ADV" Head="0">
                <Node Cat="pp" Rule="PrepNp" Head="1">
                  <Node Cat="prep" xml:id="n43001003006">χωρὶς</Node>
                  <Node Cat="np" Rule="Pron2NP" Head="0">
                    <Node Cat="pron" xml:id="n43001003007">αὐτοῦ</Node>
                  </Node>
                </Node>
              </Node>
              <Node Cat="V" Rule="Vp2V" Head="0">
                <Node Cat="vp" Rule="V2VP" Head="0">
                  <Node Cat="verb" xml:id="n43001003008">ἐγένετο</Node>
                </Node>
              </Node>
              <Node Cat="ADV" Rule="Advp2ADV" Head="0">
                <Node Cat="advp" Rule="Adv2Advp" Head="0">
                  <Node Cat="adv" xml:id="n43001003009">οὐδὲ</Node>
                </Node>
              </Node>
              <Node Cat="S" Rule="Np2S" Head="0">
                <Node Cat="np" Rule="NP-CL" Head="0">
                  <Node Cat="np" Rule="Adj2NP" Head="0">
                    <Node Cat="adjp" Rule="Adj2Adjp" Head="0">
                      <Node Cat="adj" xml:id="n43001003010">ἕν</Node>
                    </Node>
                  </Node>
                  <Node Cat="CL" Rule="S-V" Head="1">
                    <Node Cat="S" Rule="Np2S" Head="0">
                      <Node Cat="np" Rule="Pron2NP" Head="0">
                        <Node Cat="pron" xml:id="n43001003011">ὃ</Node>
                      </Node>
                    </Node>
                    <Node Cat="V" Rule="Vp2V" Head="0">
                      <Node Cat="vp" Rule="V2VP" Head="0">
                        <Node Cat="verb" xml:id="n43001003012">γέγονεν.</Node>
                      </Node>
                    </Node>
                  </Node>
                </Node>
              </Node>
            </Node>
          </Node>
        </Node>
        """;

    private const string Gen11 = """
        <Node Cat="S" Head="0">
          <Node Cat="CL" Rule="PP-V-S-O" Head="1">
            <Node Cat="PP" Rule="Pp2PP" Head="0">
              <Node Cat="pp" Rule="PrepNp" Head="1">
                <Node Cat="pp" Rule="P2PP" Head="0">
                  <Node Cat="prep" n="o010010010011">בְּ</Node>
                </Node>
                <Node Cat="np" Rule="N2NP" Head="0">
                  <Node Cat="noun" n="o010010010012">רֵאשִׁ֖ית</Node>
                </Node>
              </Node>
            </Node>
            <Node Cat="V" Rule="Vp2V" Head="0">
              <Node Cat="vp" Rule="V2VP" Head="0">
                <Node Cat="verb" n="o010010010021">בָּרָ֣א</Node>
              </Node>
            </Node>
            <Node Cat="S" Rule="Np2S" Head="0">
              <Node Cat="np" Rule="N2NP" Head="0">
                <Node Cat="noun" n="o010010010031">אֱלֹהִ֑ים</Node>
              </Node>
            </Node>
            <Node Cat="O" Rule="Np2O" Head="0">
              <Node Cat="np" Rule="NpaNp" Head="0">
                <Node Cat="np" Rule="OmpNP" Head="1">
                  <Node Cat="omp" Rule="ObjMarker" Head="0">
                    <Node Cat="om" n="o010010010041">אֵ֥ת</Node>
                  </Node>
                  <Node Cat="np" Rule="DetNP" Head="1">
                    <Node Cat="art" n="o010010010051">הַ</Node>
                    <Node Cat="np" Rule="N2NP" Head="0">
                      <Node Cat="noun" n="o010010010052">שָּׁמַ֖יִם</Node>
                    </Node>
                  </Node>
                </Node>
                <Node Cat="cjp" Rule="Cj2Cjp" Head="0">
                  <Node Cat="cj" n="o010010010061">וְ</Node>
                </Node>
                <Node Cat="np" Rule="OmpNP" Head="1">
                  <Node Cat="omp" Rule="ObjMarker" Head="0">
                    <Node Cat="om" n="o010010010062">אֵ֥ת</Node>
                  </Node>
                  <Node Cat="np" Rule="DetNP" Head="1">
                    <Node Cat="art" n="o010010010071">הָ</Node>
                    <Node Cat="np" Rule="N2NP" Head="0">
                      <Node Cat="noun" n="o010010010072">אָֽרֶץ</Node>
                    </Node>
                  </Node>
                </Node>
              </Node>
            </Node>
          </Node>
        </Node>
        """;

    private static Dictionary<string, MaculaHead> Resolve(string tree)
    {
        var xml = $"<Sentences><Sentence ref=\"X 1:1!1-1:1!1\"><Trees><Tree>{tree}</Tree></Trees></Sentence></Sentences>";
        var sentence = MaculaNodesParser.Parse(new MemoryStream(new UTF8Encoding(false).GetBytes(xml))).Single();
        var heads = MaculaHeadResolver.Resolve(sentence.Root);
        heads.Select(h => h.TokenId).Distinct().Count().ShouldBe(heads.Count, "every word is resolved exactly once");
        return heads.ToDictionary(h => h.TokenId);
    }

    private static void Expect(Dictionary<string, MaculaHead> heads, string id, string? headId, string relation, bool elided = false)
    {
        heads.ShouldContainKey(id);
        var head = heads[id];
        head.HeadId.ShouldBe(headId, $"head of {id}");
        head.Relation.ShouldBe(relation, $"label of {id}");
        head.HeadElided.ShouldBe(elided, $"elision of {id}");
    }

    [Fact]
    public void ThreeJohn_1_1_an_elided_verb_attaches_the_constituents_to_the_subject_and_marks_them()
    {
        var heads = Resolve(ThreeJohn11);

        heads.Count.ShouldBe(10);
        // the clause has no verb: the subject named as head becomes the root, the indirect object hangs on it
        Expect(heads, "n64001001002", null, "s", elided: true);
        Expect(heads, "n64001001003", "n64001001002", "io", elided: true);
        Expect(heads, "n64001001001", "n64001001002", "det");
        // inside the indirect object nothing is elided
        Expect(heads, "n64001001005", "n64001001003", "attr");
        Expect(heads, "n64001001004", "n64001001005", "det");
        Expect(heads, "n64001001008", "n64001001003", "appos");
        Expect(heads, "n64001001006", "n64001001008", "o");
        Expect(heads, "n64001001007", "n64001001008", "s");
        Expect(heads, "n64001001010", "n64001001008", "adv");
        Expect(heads, "n64001001009", "n64001001010", "prep");
    }

    [Fact]
    public void Rev_1_1_the_article_hangs_on_God_and_the_relative_pronoun_on_the_verb()
    {
        var heads = Resolve(Rev11);

        Expect(heads, "n66001001001", null, "rel");
        Expect(heads, "n66001001002", "n66001001001", "gen");
        Expect(heads, "n66001001003", "n66001001002", "appos");
        // ἣν (4) is the object of ἔδωκεν (5), ὁ (7) the article of Θεός (8)
        Expect(heads, "n66001001004", "n66001001005", "o");
        Expect(heads, "n66001001005", "n66001001001", "appos");
        Expect(heads, "n66001001006", "n66001001005", "io");
        Expect(heads, "n66001001007", "n66001001008", "det");
        Expect(heads, "n66001001008", "n66001001005", "s");
    }

    [Fact]
    public void John_1_3_coordinated_clauses_hang_on_the_first_verb_and_the_relative_clause_on_its_antecedent()
    {
        var heads = Resolve(John13);

        Expect(heads, "n43001003004", null, "rel");
        Expect(heads, "n43001003001", "n43001003004", "s");
        Expect(heads, "n43001003002", "n43001003003", "prep");
        Expect(heads, "n43001003003", "n43001003004", "adv");
        Expect(heads, "n43001003005", "n43001003004", "conj");
        Expect(heads, "n43001003008", "n43001003004", "conj");
        Expect(heads, "n43001003006", "n43001003007", "prep");
        Expect(heads, "n43001003007", "n43001003008", "adv");
        Expect(heads, "n43001003009", "n43001003008", "adv");
        Expect(heads, "n43001003010", "n43001003008", "s");
        Expect(heads, "n43001003011", "n43001003012", "s");
        Expect(heads, "n43001003012", "n43001003010", "appos");
    }

    [Fact]
    public void Gen_1_1_prefix_morphemes_hang_on_their_stem_and_the_second_object_is_coordinated()
    {
        var heads = Resolve(Gen11);

        heads.Count.ShouldBe(11);
        Expect(heads, "o010010010021", null, "rel");
        // בְּ + רֵאשִׁית: the prefix is the preposition of the stem (same STEP word), the stem an adverbial of the verb
        Expect(heads, "o010010010011", "o010010010012", "prep");
        Expect(heads, "o010010010012", "o010010010021", "adv");
        Expect(heads, "o010010010031", "o010010010021", "s");
        Expect(heads, "o010010010041", "o010010010052", "rel");
        Expect(heads, "o010010010051", "o010010010052", "det");
        Expect(heads, "o010010010052", "o010010010021", "o");
        Expect(heads, "o010010010061", "o010010010052", "conj");
        Expect(heads, "o010010010062", "o010010010072", "rel");
        Expect(heads, "o010010010071", "o010010010072", "det");
        Expect(heads, "o010010010072", "o010010010052", "conj");
    }

    [Fact]
    public void Only_the_sentence_root_has_no_head()
    {
        foreach (var tree in new[] { ThreeJohn11, Rev11, John13, Gen11 })
        {
            Resolve(tree).Values.Count(h => h.HeadId is null).ShouldBe(1);
        }
    }

    [Fact]
    public void A_headless_conjunction_clause_hangs_the_clause_on_its_context_and_the_conjunction_on_the_clause_verb()
    {
        // Conj-CL has no Head attribute in MACULA: [conj, CL]
        var heads = Resolve("""
            <Node Cat="S" Head="0">
              <Node Cat="CL" Rule="S-V" Head="1">
                <Node Cat="S" Rule="Np2S" Head="0"><Node Cat="np" Rule="N2NP" Head="0"><Node Cat="noun" xml:id="n1">a</Node></Node></Node>
                <Node Cat="V" Rule="Vp2V" Head="0"><Node Cat="verb" xml:id="n2">b</Node></Node>
                <Node Cat="ADV" Rule="CL2ADV" Head="0">
                  <Node Cat="CL" Rule="Conj-CL">
                    <Node Cat="conj" xml:id="n3">ὅτι</Node>
                    <Node Cat="CL" Rule="V-O" Head="0">
                      <Node Cat="V" Rule="Vp2V" Head="0"><Node Cat="verb" xml:id="n4">c</Node></Node>
                      <Node Cat="O" Rule="Np2O" Head="0"><Node Cat="np" Rule="N2NP" Head="0"><Node Cat="noun" xml:id="n5">d</Node></Node></Node>
                    </Node>
                  </Node>
                </Node>
              </Node>
            </Node>
            """);

        Expect(heads, "n2", null, "rel");
        Expect(heads, "n1", "n2", "s");
        Expect(heads, "n4", "n2", "adv");
        Expect(heads, "n3", "n4", "conj");
        Expect(heads, "n5", "n4", "o");
    }

    [Fact]
    public void A_conjunction_that_the_root_names_as_head_gives_way_to_the_clause()
    {
        var heads = Resolve("""
            <Node Cat="S" Head="0">
              <Node Cat="cjp" Rule="Cj2Cjp" Head="0"><Node Cat="cj" n="o1">כִּי</Node></Node>
              <Node Cat="CL" Rule="V-S" Head="0">
                <Node Cat="V" Rule="Vp2V" Head="0"><Node Cat="verb" n="o2">אֵלֵךְ</Node></Node>
                <Node Cat="S" Rule="Np2S" Head="0"><Node Cat="np" Rule="N2NP" Head="0"><Node Cat="noun" n="o3">אָנִי</Node></Node></Node>
              </Node>
            </Node>
            """);

        Expect(heads, "o2", null, "rel");
        Expect(heads, "o1", "o2", "conj");
        Expect(heads, "o3", "o2", "s");
    }

    [Fact]
    public void An_elided_clause_below_a_verb_attaches_all_its_constituents_to_that_verb()
    {
        var heads = Resolve("""
            <Node Cat="S" Head="0">
              <Node Cat="CL" Rule="S-V-ADV" Head="1">
                <Node Cat="S" Rule="Np2S" Head="0"><Node Cat="np" Rule="N2NP" Head="0"><Node Cat="noun" xml:id="n1">a</Node></Node></Node>
                <Node Cat="V" Rule="Vp2V" Head="0"><Node Cat="verb" xml:id="n2">b</Node></Node>
                <Node Cat="ADV" Rule="CL2ADV" Head="0">
                  <Node Cat="CL" Rule="S-ADV" Head="0" ClType="VerbElided">
                    <Node Cat="S" Rule="Np2S" Head="0"><Node Cat="np" Rule="N2NP" Head="0"><Node Cat="noun" xml:id="n3">c</Node></Node></Node>
                    <Node Cat="ADV" Rule="pp2ADV" Head="0"><Node Cat="adv" xml:id="n4">d</Node></Node>
                  </Node>
                </Node>
              </Node>
            </Node>
            """);

        Expect(heads, "n3", "n2", "s", elided: true);
        Expect(heads, "n4", "n2", "adv", elided: true);
        Expect(heads, "n1", "n2", "s");
    }

    [Theory]
    [InlineData("S", "s")]
    [InlineData("O", "o")]
    [InlineData("IO", "io")]
    [InlineData("O2", "o2")]
    [InlineData("P", "p")]
    [InlineData("ADV", "adv")]
    [InlineData("PP", "adv")]
    [InlineData("V", "v")]
    [InlineData("VC", "vc")]
    [InlineData("conj", "conj")]
    [InlineData("cjp", "conj")]
    [InlineData("CL", "conj")]
    [InlineData("ptcl", "rel")]
    [InlineData("OC", "rel")]
    public void Clause_roles_map_to_label_codes(string cat, string expected) => MaculaHeadResolver.ClauseRole(cat).ShouldBe(expected);

    [Theory]
    [InlineData("np", "DetNP", "det", "det")]
    [InlineData("np", "NPofNP", "np", "gen")]
    [InlineData("np", "Np-Appos", "np", "appos")]
    [InlineData("np", "NP-CL", "CL", "appos")]
    [InlineData("pp", "PrepNp", "prep", "prep")]
    [InlineData("pp", "PrepNp", "pp", "prep")]
    [InlineData("np", "NpAdjp", "adjp", "attr")]
    [InlineData("np", "NP-Demo", "np", "attr")]
    [InlineData("np", "NpaNp", "np", "conj")]
    [InlineData("np", "NpaNp", "cjp", "conj")]
    [InlineData("np", "Conj3Np", "np", "conj")]
    [InlineData("pp", "Conj2Pp", "pp", "conj")]
    [InlineData("np", "NpRelp", "relp", "rel")]
    [InlineData("np", "SomethingNew", "intj", "rel")]
    public void Phrase_rules_map_to_label_codes(string parentCat, string rule, string childCat, string expected)
    {
        var parent = new MaculaNode(parentCat, rule, null, 0, null, null, []);
        var child = new MaculaNode(childCat, null, null, null, null, null, []);

        MaculaHeadResolver.PhraseRelation(parent, child).ShouldBe(expected);
    }
}
