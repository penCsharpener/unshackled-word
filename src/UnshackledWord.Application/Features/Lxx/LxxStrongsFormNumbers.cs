using System.Collections.Frozen;
using System.Globalization;

namespace UnshackledWord.Application.Features.Lxx;

/// <summary>
/// MACULA's <c>greekstrong</c> uses the old Strong's numbers of inflected forms (σου = 4675, ἔσται = 2071), STEP the number of the lemma
/// (G4771, G1510). This table maps them (roadmap 0043.2); candidates come from the report of the SeedDb verb <c>lxx-equivalents-check</c>. A row
/// belongs here only when the source number stands for a form or combination in TBESG, <c>StepGreekWords</c> never uses it, and the target is the
/// number STEP gives that word. So the first person plural and enclitics go to G3165 (STEP's number for μου, ἡμῶν), not to G1473.
/// </summary>
public static class LxxStrongsFormNumbers
{
    public static readonly FrozenDictionary<int, int> Lemmas = new Dictionary<int, int>
    {
        // ἐγώ: ἐμαυτοῦ, ἐμέ, ἐμοί, ἐμός, ἐμοῦ, κἀγώ
        [1683] = 1473, [1691] = 1473, [1698] = 1473, [1699] = 1473, [1700] = 1473, [2504] = 1473,
        // μέ: ἡμᾶς, ἡμεῖς, ἡμῖν, ἡμῶν, μοί, μοῦ
        [2248] = 3165, [2249] = 3165, [2254] = 3165, [2257] = 3165, [3427] = 3165, [3450] = 3165,
        // σύ: σέ, σεαυτοῦ, σοί, σοῦ, σός, ὑμᾶς, ὑμεῖς, ὑμῖν, ὑμῶν
        [4571] = 4771, [4572] = 4771, [4671] = 4771, [4674] = 4771, [4675] = 4771, [5209] = 4771, [5210] = 4771, [5213] = 4771, [5216] = 4771,
        // εἰμί: εἶ, εἴην, ἔσομαι, ἐσμέν, ἐστέ, ἐστί, ἔστω, εἰσί, ἤμην, ἦν, ἴσθι, ἤτω, ὦ, ὤν
        [1488] = 1510, [1498] = 1510, [1526] = 1510, [2070] = 1510, [2071] = 1510, [2075] = 1510, [2076] = 1510, [2077] = 1510, [2252] = 1510, [2258] = 1510, [2277] = 1510, [2468] = 1510, [5600] = 1510, [5607] = 1510,
        // οὗτος: ταύταις, ταῦτα, ταύτῃ, τοῦτο, τούτοις, τοῦτον, τούτου, τούτους, τούτῳ, τούτων
        [5023] = 3778, [5025] = 3778, [5026] = 3778, [5124] = 3778, [5125] = 3778, [5126] = 3778, [5127] = 3778, [5128] = 3778, [5129] = 3778, [5130] = 3778,
        // αὐτός: αὑτοῦ
        [848] = 846,
        // οὐ: οὐ μή, οὐκέτι
        [3364] = 3756, [3765] = 3756,
        // μή: μὴ οὐκ, μήποτε
        [3378] = 3361, [3379] = 3361,
        // ἀπέχω: ἀπέχει, ἀπέχομαι
        [566] = 568, [567] = 568,
        // δοῦλος: δούλη, δοῦλον
        [1399] = 1401, [1400] = 1401,
        [680] = 681, // ἅπτω
        [756] = 757, // ἄρχομαι
        [1181] = 1182, // δεκάτη
        [2909] = 2908, // κρείττων
        [3391] = 1520, // μία
        [3397] = 3398, // μικρόν
        [3415] = 3403, // μνάομαι
        [3755] = 3748, // ὅτου
        [4113] = 4116, // πλατεῖα
        [4412] = 4413, // πρῶτον
        [5224] = 5225, // ὑπάρχοντα
        [5305] = 5306, // ὕστερον
    }.ToFrozenDictionary();

    /// <summary>
    /// <c>greekstrong</c> in STEP form (<c>G0746</c>), mapped to the lemma; null when the cell is not a number or TBESG and the table do not know it.
    /// </summary>
    /// <param name="source">The cell as delivered.</param>
    /// <param name="tbesgNumbers">The numbers TBESG has (<c>StepStrongsLexicon</c>, Greek).</param>
    public static string? Resolve(string? source, IReadOnlySet<int> tbesgNumbers)
    {
        if (!int.TryParse(source, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            return null;
        }

        if (Lemmas.TryGetValue(number, out var lemma))
        {
            number = lemma;
        }
        else if (!tbesgNumbers.Contains(number))
        {
            return null;
        }

        return string.Create(CultureInfo.InvariantCulture, $"G{number:D4}");
    }
}
