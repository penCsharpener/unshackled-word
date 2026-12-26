namespace UnshackledWord.Application.Features.Speakers;

/// <summary>How the colour of a German word compares with the speakers of the original words it is linked to.</summary>
public enum SpeakerGermanCase
{
    /// <summary>Both show the same, or the word has no linked original word.</summary>
    Consistent,

    /// <summary>(a) The German word is coloured, and at least one linked word shows another speaker or, not all of them, none.</summary>
    Differs,

    /// <summary>(b) The German word has no speaker although all linked words have the same one.</summary>
    Missing,

    /// <summary>(c) The German word is coloured, but none of its linked words has a speaker.</summary>
    Unsupported,

    /// <summary>The German word has no speaker and its linked words do not agree.</summary>
    Mixed,
}

/// <summary>Why a Septuagint word has its speaker colour or none.</summary>
public enum SpeakerLxxCase
{
    Coloured,

    /// <summary>All linked Hebrew words are the narrator's or open.</summary>
    Narrator,

    NoLink,

    /// <summary>The linked Hebrew words do not show the same speaker.</summary>
    Disagree,

    /// <summary>A linked Hebrew word is not one of the chapter's original words.</summary>
    OutsideChapter,
}

/// <summary>The rules of the consistency report (roadmap 0041.5g), pure. Speaker null = no colour.</summary>
public static class SpeakerConsistency
{
    public static SpeakerGermanCase German(int? shown, IReadOnlyList<int?> linked)
    {
        if (linked.Count == 0 || linked.All(s => s == shown))
        {
            return SpeakerGermanCase.Consistent;
        }

        if (shown is not null)
        {
            return linked.All(s => s is null) ? SpeakerGermanCase.Unsupported : SpeakerGermanCase.Differs;
        }

        return linked.All(s => s == linked[0]) ? SpeakerGermanCase.Missing : SpeakerGermanCase.Mixed;
    }

    /// <summary>
    /// A Septuagint word takes the speaker of the Hebrew words it is linked to when all agree, as the browser does (<c>SpeakerStore.colorOfAll</c>).
    /// </summary>
    /// <param name="links">STEP Hebrew word ids of the links readers see (confirmed).</param>
    /// <param name="originals">The original words of the chapter.</param>
    public static (SpeakerLxxCase Case, int? SpeakerId) Lxx(IReadOnlyList<int> links, IReadOnlyDictionary<int, SpeakerOriginalWord> originals)
    {
        if (links.Count == 0)
        {
            return (SpeakerLxxCase.NoLink, null);
        }

        if (!links.All(originals.ContainsKey))
        {
            return (SpeakerLxxCase.OutsideChapter, null);
        }

        var speakers = links.Select(id => originals[id].Value?.SpeakerId).Distinct().ToList();
        return speakers switch
        {
            [null] => (SpeakerLxxCase.Narrator, null),
            [{ } speaker] => (SpeakerLxxCase.Coloured, speaker),
            _ => (SpeakerLxxCase.Disagree, null),
        };
    }
}
