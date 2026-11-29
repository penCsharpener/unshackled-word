using System.Xml;
using System.Xml.Linq;

namespace UnshackledWord.Seeding.Macula;

/// <summary>
/// One node of a MACULA syntax tree (<c>nodes/*.xml</c>). Phrase nodes carry <see cref="Cat"/>, <see cref="Rule"/> and <see cref="Head"/> (the index of the
/// head child); a word (Greek) or morpheme (Hebrew) leaf has no children and its <c>xml:id</c> in <see cref="WordId"/>.
/// <see cref="ClType"/> is set on clauses (<c>VerbElided</c> …).
/// </summary>
public sealed record MaculaNode(
    string Cat,
    string? Rule,
    string? ClType,
    int? Head,
    string? NodeId,
    string? WordId,
    IReadOnlyList<MaculaNode> Children)
{
    public bool IsLeaf => WordId is not null;
}

/// <summary>A sentence tree: the Greek <c>ref</c> range (<c>MAT 1:1!1-1:1!8</c>) or the Hebrew <c>verse</c>, and the root node.</summary>
public sealed record MaculaSentence(string Ref, MaculaNode Root);

/// <summary>
/// Streams the sentences of a MACULA <c>nodes/*.xml</c> file (roadmap 0033.3, used from 0033.4 on to derive heads): the file is read with an
/// <see cref="XmlReader"/> and only one sentence at a time is held in memory. Greek leaves are <c>Node</c> elements with an <c>xml:id</c>; Hebrew leaves
/// are <c>Node</c> elements with an <c>n</c> attribute (the morpheme's <c>xml:id</c>, also on their <c>m</c> child, which is skipped). No head is derived here.
/// </summary>
public static class MaculaNodesParser
{
    private static readonly XNamespace Xml = XNamespace.Xml;

    public static IEnumerable<MaculaSentence> Parse(Stream stream)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, IgnoreWhitespace = true, IgnoreComments = true };
        using var reader = XmlReader.Create(stream, settings);

        reader.MoveToContent();
        while (!reader.EOF)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.Name == "Sentence")
            {
                var sentenceRef = reader.GetAttribute("ref") ?? reader.GetAttribute("verse") ?? string.Empty;
                using var subtree = reader.ReadSubtree();
                var element = XElement.Load(subtree);
                var root = element.Descendants("Node").FirstOrDefault() ?? throw new FormatException($"MACULA sentence {sentenceRef} has no tree.");
                yield return new MaculaSentence(sentenceRef, ToNode(root));
                reader.Read();
            }
            else
            {
                reader.Read();
            }
        }
    }

    private static MaculaNode ToNode(XElement element)
    {
        var children = element.Elements("Node").Select(ToNode).ToList();
        var wordId = (string?)element.Attribute(Xml + "id") ?? (string?)element.Attribute("n");
        return new MaculaNode(
            (string?)element.Attribute("Cat") ?? string.Empty,
            (string?)element.Attribute("Rule"),
            (string?)element.Attribute("ClType"),
            int.TryParse((string?)element.Attribute("Head"), out var head) ? head : null,
            (string?)element.Attribute("nodeId"),
            children.Count == 0 ? wordId : null,
            children);
    }
}
