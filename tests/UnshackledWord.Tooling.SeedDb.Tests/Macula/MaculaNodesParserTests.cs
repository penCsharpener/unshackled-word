using System.Text;
using UnshackledWord.Seeding.Macula;

namespace UnshackledWord.Tooling.SeedDb.Tests.Macula;

public class MaculaNodesParserTests
{
    private const string GreekXml = """
        <?xml version='1.0' encoding='UTF-8'?>
        <Sentences>
          <Sentence ref="REV 1:1!1-1:1!2">
            <Trees>
              <Tree>
                <Node Cat="S" Head="0" nodeId="660010010010011">
                  <Node Cat="CL" Start="0" End="1" Rule="S-V" Head="1" ClType="Verbless" nodeId="660010010010010">
                    <Node Cat="np" Start="0" End="0" Rule="N2NP" Head="0" nodeId="660010010010009">
                      <Node xml:id="n66001001001" ref="REV 1:1!1" Cat="noun" Start="0" End="0" nodeId="660010010010008">Ἀποκάλυψις</Node>
                    </Node>
                    <Node Cat="V" Start="1" End="1" Rule="Verb2V" Head="0" nodeId="660010010020007">
                      <Node xml:id="n66001001002" ref="REV 1:1!2" Cat="verb" Start="1" End="1" nodeId="660010010020006">ἔδωκεν</Node>
                    </Node>
                  </Node>
                </Node>
              </Tree>
            </Trees>
          </Sentence>
          <Sentence ref="REV 1:1!3-1:1!3">
            <Trees><Tree><Node Cat="S" Head="0"><Node xml:id="n66001001003" ref="REV 1:1!3" Cat="conj">καὶ</Node></Node></Tree></Trees>
          </Sentence>
        </Sentences>
        """;

    private const string HebrewXml = """
        <?xml version='1.0' encoding='UTF-8'?>
        <Sentences>
           <Sentence verse="GEN 1:1">
              <Trees>
                 <Tree>
                    <Node Cat="S" Head="0" nodeId="0100100100110111">
                       <Node Cat="CL" Rule="PP-V-S-O" Head="1" nodeId="0100100100110110">
                          <Node Cat="pp" Rule="PrepNp" Head="1">
                             <Node Cat="p" Rule="P2PP" Head="0">
                                <Node n="o010010010011" Cat="prep" morphId="010010010011">
                                   <m word="GEN 1:1!1" xml:id="o010010010011" morph="R">בְּ</m>
                                </Node>
                             </Node>
                             <Node Cat="np" Rule="N2NP" Head="0">
                                <Node n="o010010010012" Cat="noun" morphId="010010010012">
                                   <m word="GEN 1:1!1" xml:id="o010010010012" morph="Ncfsa">רֵאשִׁ֖ית</m>
                                </Node>
                             </Node>
                          </Node>
                       </Node>
                    </Node>
                 </Tree>
              </Trees>
           </Sentence>
        </Sentences>
        """;

    private static List<MaculaSentence> Parse(string xml) => [.. MaculaNodesParser.Parse(new MemoryStream(new UTF8Encoding(false).GetBytes(xml)))];

    private static IEnumerable<MaculaNode> Leaves(MaculaNode node) => node.IsLeaf ? [node] : node.Children.SelectMany(Leaves);

    [Fact]
    public void Greek_sentences_keep_the_tree_with_heads_and_rules()
    {
        var sentences = Parse(GreekXml);

        sentences.Select(s => s.Ref).ShouldBe(["REV 1:1!1-1:1!2", "REV 1:1!3-1:1!3"]);
        var clause = sentences[0].Root.Children.Single();
        clause.Cat.ShouldBe("CL");
        clause.Rule.ShouldBe("S-V");
        clause.Head.ShouldBe(1);
        clause.ClType.ShouldBe("Verbless");
        clause.Children.Select(c => c.Cat).ShouldBe(["np", "V"]);
        Leaves(sentences[0].Root).Select(l => l.WordId).ShouldBe(["n66001001001", "n66001001002"]);
        sentences[1].Root.Children.Single().WordId.ShouldBe("n66001001003");
    }

    [Fact]
    public void Hebrew_leaves_take_the_morpheme_id_from_the_n_attribute()
    {
        var sentences = Parse(HebrewXml);

        sentences.Single().Ref.ShouldBe("GEN 1:1");
        var leaves = Leaves(sentences[0].Root).ToList();
        leaves.Select(l => l.WordId).ShouldBe(["o010010010011", "o010010010012"]);
        leaves.ShouldAllBe(l => l.Children.Count == 0);
        sentences[0].Root.Children.Single().Children.Single().Rule.ShouldBe("PrepNp");
    }

    [Fact]
    public void A_sentence_without_a_tree_is_an_error()
    {
        Should.Throw<FormatException>(() => Parse("<Sentences><Sentence ref=\"X 1:1!1\"><Trees/></Sentence></Sentences>"));
    }
}
