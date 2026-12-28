using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Application.Tests.Features.ColorLayers;

/// <summary>Roadmap 0044.3: who may write, what deleting a style needs, and what the answer tells whom.</summary>
public class ColorLayerServiceTests
{
    private readonly IColorLayerRepository _repository = Substitute.For<IColorLayerRepository>();

    private ColorLayerService Service() => new(_repository, Substitute.For<IColorBulkTagRepository>());

    [Theory]
    [InlineData(5, true)]
    [InlineData(6, false)]
    [InlineData(null, false)]
    public void Only_the_creator_writes_and_nobody_writes_an_imported_layer(int? creator, bool expected) =>
        ColorLayerRules.MayWrite(creator, 5).ShouldBe(expected);

    [Theory]
    [InlineData(0, 0, null, false, false, ColorWriteStatus.Ok)]
    [InlineData(1, 0, null, false, false, ColorWriteStatus.InUse)]
    [InlineData(0, 1, null, false, false, ColorWriteStatus.InUse)]
    [InlineData(1, 1, null, false, true, ColorWriteStatus.Ok)]
    [InlineData(1, 1, 8, true, false, ColorWriteStatus.Ok)]
    [InlineData(1, 1, 8, false, false, ColorWriteStatus.BadMoveTarget)]
    [InlineData(1, 1, 7, true, false, ColorWriteStatus.BadMoveTarget)]
    public void A_style_in_use_is_deleted_only_with_a_decision(int spans, int rules, int? moveTo, bool targetInLayer, bool withTags, ColorWriteStatus expected) =>
        ColorLayerRules.CheckStyleDelete(new ColorStyleUsage(spans, rules), 7, moveTo, targetInLayer, withTags).ShouldBe(expected);

    [Fact]
    public async Task The_author_name_is_only_for_signed_in_callers_and_mine_only_for_the_creator()
    {
        _repository.ListAsync(Arg.Any<ColorLayerViewer>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns([new ColorLayerRecord { Id = 1, Name = "Engel", CreatorUserId = 5, CreatorName = "Anna" }, new ColorLayerRecord { Id = 2, Name = "Import" }]);
        _repository.ListStylesAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns([new ColorStyleRecord { Id = 7, LayerId = 1, Name = "Bote", Underline = "green" }]);

        var anonymous = (await Service().ListAsync(new ColorLayerViewer(null, false), TestContext.Current.CancellationToken)).Layers;
        var creator = (await Service().ListAsync(new ColorLayerViewer(5, false), TestContext.Current.CancellationToken)).Layers;
        var maintainer = (await Service().ListAsync(new ColorLayerViewer(6, true), TestContext.Current.CancellationToken)).Layers;

        anonymous.ShouldAllBe(l => l.AuthorName == null && !l.Mine);
        creator.Select(l => l.Mine).ShouldBe([true, false]);
        creator[0].AuthorName.ShouldBe("Anna");
        maintainer.ShouldAllBe(l => !l.Mine);
        creator.Select(l => l.Imported).ShouldBe([false, true]);
        creator[0].Styles.Single().Underline.ShouldBe("green");
        creator[1].Styles.ShouldBeEmpty();
    }

    [Fact]
    public async Task Texts_are_trimmed_and_an_empty_description_is_none()
    {
        await Service().CreateLayerAsync(5, new CreateColorLayerRequest { Name = " Engel ", Description = "  ", Cc0 = true }, TestContext.Current.CancellationToken);

        await _repository.Received(1).CreateLayerAsync(5, "Engel", null, Arg.Any<CancellationToken>());
    }
}
