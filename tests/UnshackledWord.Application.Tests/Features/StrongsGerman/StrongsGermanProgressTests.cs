using UnshackledWord.Application.Features.StrongsGerman;

namespace UnshackledWord.Application.Tests.Features.StrongsGerman;

public class StrongsGermanProgressTests
{
    [Fact]
    public void Build_OrdersKinds_FillsMissingOnes_AndSumsTheTotal()
    {
        var progress = StrongsGermanProgress.Build([
            new StrongsGermanProgressRow("strongsDef", 10, 2, 3, 1),
            new StrongsGermanProgressRow("lexicon", 20, 5, 5, 0),
        ]);

        progress.Kinds.Select(k => k.Kind).ShouldBe(["lexicon", "derivation", "strongsDef"]);
        progress.Kinds[0].Outstanding.ShouldBe(10);
        progress.Kinds[1].Translatable.ShouldBe(0);
        progress.Kinds[2].Outstanding.ShouldBe(4);
        progress.Total.Kind.ShouldBe("total");
        progress.Total.Translatable.ShouldBe(30);
        progress.Total.Proposed.ShouldBe(8);
        progress.Total.Outstanding.ShouldBe(14);
    }

    [Fact]
    public void Outstanding_IsNeverNegative() =>
        StrongsGermanProgress.Build([new StrongsGermanProgressRow("lexicon", 1, 1, 1, 1)]).Kinds[0].Outstanding.ShouldBe(0);
}
