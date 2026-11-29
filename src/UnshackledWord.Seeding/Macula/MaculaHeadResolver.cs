using UnshackledWord.Application.Features.Macula;

namespace UnshackledWord.Seeding.Macula;

/// <summary>The derived head of one MACULA token (roadmap 0033.4): <see cref="HeadId"/> is null only for a sentence root.</summary>
public sealed record MaculaHead(string TokenId, string? HeadId, string Relation, bool HeadElided);

/// <summary>
/// Derives word to word heads and labels from a MACULA phrase tree (roadmap 0033.4, 03-import-and-model.md "Deriving the head"). Pure.
/// Every phrase names its head child (<c>Head="k"</c>), so the lexical head of a phrase is the lexical head of that child, recursively. A word hangs on the
/// lexical head of the nearest ancestor phrase whose lexical head is not the word itself; walking top-down this is the "governor" handed to each
/// non-head child, while the head child inherits the governor and label of its phrase.
/// Label: below a clause (<c>Cat="CL"</c>) the role of the child (<c>S O IO O2 P ADV V VC</c>), otherwise <see cref="PhraseRelation"/> from the phrase rule and
/// the child. Headless clauses (<c>Conj-CL</c>, <c>sub-CL</c>, <c>that-VP</c>: a conjunction and a clause) take the first child that is no conjunction as head;
/// so does a phrase whose named head is a conjunction while a sibling is none (Hebrew sentence roots that start with a conjunction phrase).
/// An elided clause (<c>ClType="VerbElided"</c>) has no lexical head to hang its constituents on: they attach to the clause's governor with
/// <c>HeadElided</c>; when the clause is the sentence root (no governor) the constituent MACULA names as head becomes the root and the others hang on it.
/// </summary>
public static class MaculaHeadResolver
{
    private static readonly HashSet<string> ConjunctionCats = new(StringComparer.Ordinal) { "conj", "cjp", "cj" };

    // The rule decides the label whenever it is listed, whatever the child is (the Greek and Hebrew rule names are listed together). 03-import-and-model.md:
    // NPofNP -> gen, NP-CL / apposition -> appos, PrepNp -> prep, DetNP -> det; the rest of the table keeps same-category children (a second np in NP-Demo)
    // from being read as coordination and sorts the relative clause rules.
    private static readonly Dictionary<string, string> RuleLabels = new(StringComparer.Ordinal)
    {
        ["NPofNP"] = MaculaRelations.Genitive,
        ["ofNPNP"] = MaculaRelations.Genitive,
        ["AdjpofNp"] = MaculaRelations.Genitive,

        ["Np-Appos"] = MaculaRelations.Apposition,
        ["NP-CL"] = MaculaRelations.Apposition,
        ["CL-NP"] = MaculaRelations.Apposition,
        ["NpCL"] = MaculaRelations.Apposition,
        ["NpInf"] = MaculaRelations.Apposition,

        ["PrepNp"] = MaculaRelations.Preposition,
        ["PrepCL"] = MaculaRelations.Preposition,

        ["DetNP"] = MaculaRelations.Determiner,
        ["DetCL"] = MaculaRelations.Determiner,
        ["DetAdj"] = MaculaRelations.Determiner,
        ["DetAdjp"] = MaculaRelations.Determiner,
        ["DetNump"] = MaculaRelations.Determiner,
        ["DetAdv"] = MaculaRelations.Determiner,
        ["NPDet"] = MaculaRelations.Determiner,

        ["NP-Demo"] = MaculaRelations.Attribute,
        ["Demo-NP"] = MaculaRelations.Attribute,
        ["NPDetAdj"] = MaculaRelations.Attribute,
        ["QuanNP"] = MaculaRelations.Attribute,
        ["PpNump"] = MaculaRelations.Attribute,

        ["relCL"] = MaculaRelations.Rel,
        ["relNp"] = MaculaRelations.Rel,
        ["NpRelp"] = MaculaRelations.Rel,
        ["PpRelp"] = MaculaRelations.Rel,
        ["OmpRelp"] = MaculaRelations.Rel,
        ["OmpNP"] = MaculaRelations.Rel,
        ["NounX"] = MaculaRelations.Rel,
        ["VerbX"] = MaculaRelations.Rel,
        ["AdvX"] = MaculaRelations.Rel,
        ["BeVerb"] = MaculaRelations.Rel,
        ["VerbBe"] = MaculaRelations.Rel,
    };

    private static readonly HashSet<string> AttributeCats = new(StringComparer.Ordinal)
    {
        "adjp", "adj", "nump", "num", "pron", "advp", "adv", "pp", "np",
    };

    /// <summary>Resolves every word (Greek) or morpheme (Hebrew) leaf of one sentence tree.</summary>
    public static IReadOnlyList<MaculaHead> Resolve(MaculaNode root)
    {
        var result = new List<MaculaHead>();
        Assign(root, null, MaculaRelations.Rel, false, result);
        return result;
    }

    /// <summary>The label of a clause constituent by its function category; coordinated clauses and conjunctions are <c>conj</c>, everything unknown <c>rel</c>.</summary>
    public static string ClauseRole(string cat) => cat switch
    {
        "S" => MaculaRelations.Subject,
        "O" => MaculaRelations.Object,
        "IO" => MaculaRelations.IndirectObject,
        "O2" => MaculaRelations.SecondObject,
        "P" => MaculaRelations.Predicate,
        "ADV" or "PP" or "advp" or "pp" => MaculaRelations.Adverbial,
        "V" => MaculaRelations.Verb,
        "VC" => MaculaRelations.VerbComplement,
        "conj" or "cjp" or "cj" or "CL" => MaculaRelations.Conjunction,
        _ => MaculaRelations.Rel,
    };

    /// <summary>The label of a non-head child below a phrase that is no clause: decided by the child's category (conjunction, determiner, preposition), then the rule table, then coordination, then attribute.</summary>
    public static string PhraseRelation(MaculaNode parent, MaculaNode child)
    {
        if (ConjunctionCats.Contains(child.Cat))
        {
            return MaculaRelations.Conjunction;
        }

        if (parent.Rule is not null && RuleLabels.TryGetValue(parent.Rule, out var byRule))
        {
            return byRule;
        }

        switch (child.Cat)
        {
            case "det" or "art":
                return MaculaRelations.Determiner;
            case "prep":
                return MaculaRelations.Preposition;
        }

        // the Hebrew root S holds the chained clauses of a sentence
        if (parent.Cat == "S" && child.Cat == "CL")
        {
            return MaculaRelations.Conjunction;
        }

        if (child.Cat == parent.Cat)
        {
            return MaculaRelations.Conjunction;
        }

        return AttributeCats.Contains(child.Cat) ? MaculaRelations.Attribute : MaculaRelations.Rel;
    }

    private static string Label(MaculaNode parent, MaculaNode child) => parent.Cat == "CL" ? ClauseRole(child.Cat) : PhraseRelation(parent, child);

    private static int HeadIndex(MaculaNode node)
    {
        var firstContent = -1;
        for (var i = 0; i < node.Children.Count; i++)
        {
            if (!ConjunctionCats.Contains(node.Children[i].Cat))
            {
                firstContent = i;
                break;
            }
        }

        // The Hebrew sentence root names a leading conjunction phrase (גַּם כִּי) as its head; the words of the clause must not hang on a conjunction,
        // so a conjunction head gives way to the first sibling that is none. A phrase made of conjunctions only keeps its head.
        if (node.Head is { } head && head >= 0 && head < node.Children.Count)
        {
            return ConjunctionCats.Contains(node.Children[head].Cat) && firstContent >= 0 ? firstContent : head;
        }

        return Math.Max(firstContent, 0);
    }

    private static string? LexicalHead(MaculaNode node)
    {
        while (!node.IsLeaf)
        {
            if (node.Children.Count == 0)
            {
                return null;
            }

            node = node.Children[HeadIndex(node)];
        }

        return node.WordId;
    }

    private static void Assign(MaculaNode node, string? governor, string relation, bool elided, List<MaculaHead> result)
    {
        if (node.IsLeaf)
        {
            result.Add(new MaculaHead(node.WordId!, governor, relation, elided));
            return;
        }

        if (node.Children.Count == 0)
        {
            return;
        }

        var headIndex = HeadIndex(node);
        if (node.Cat == "CL" && node.ClType == "VerbElided")
        {
            var pseudoHead = LexicalHead(node.Children[headIndex]);
            for (var i = 0; i < node.Children.Count; i++)
            {
                var child = node.Children[i];
                var childGovernor = governor ?? (i == headIndex ? null : pseudoHead);
                Assign(child, childGovernor, Label(node, child), true, result);
            }

            return;
        }

        var headWord = LexicalHead(node.Children[headIndex]);
        for (var i = 0; i < node.Children.Count; i++)
        {
            var child = node.Children[i];
            if (i == headIndex)
            {
                Assign(child, governor, relation, elided, result);
            }
            else
            {
                Assign(child, headWord, Label(node, child), false, result);
            }
        }
    }
}
