using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Application.Tests.Features.ColorLayers;

/// <summary>Roadmap 0044.3: what a layer and a style must have before anything is written.</summary>
public class ColorLayerValidatorsTests
{
    private static bool StyleIsValid(CreateColorStyleRequest request) => new SaveColorStyleRequestValidator().Validate(request).IsValid;

    [Fact]
    public void A_layer_needs_the_cc0_confirmation()
    {
        var validator = new CreateColorLayerRequestValidator();

        validator.Validate(new CreateColorLayerRequest { Name = "Personen", Cc0 = true }).IsValid.ShouldBeTrue();
        validator.Validate(new CreateColorLayerRequest { Name = "Personen" }).Errors.Select(e => e.PropertyName).ShouldBe(["Cc0"]);
    }

    [Fact]
    public void A_style_needs_at_least_one_mark()
    {
        StyleIsValid(new CreateColorStyleRequest { Name = "Engel" }).ShouldBeFalse();
        StyleIsValid(new CreateColorStyleRequest { Name = "Engel", QuotesDouble = true }).ShouldBeFalse();
        StyleIsValid(new CreateColorStyleRequest { Name = "Engel", Italic = true }).ShouldBeTrue();
        StyleIsValid(new CreateColorStyleRequest { Name = "Engel", MarginLine = "teal" }).ShouldBeTrue();
        StyleIsValid(new CreateColorStyleRequest { Name = "Engel", Background = "yellow", Underline = "green" }).ShouldBeTrue();
    }

    [Fact]
    public void Every_mark_takes_only_a_known_colour_name_or_a_hex_colour()
    {
        Action<CreateColorStyleRequest, string>[] marks =
        [
            (s, c) => s.Background = c, (s, c) => s.Brackets = c, (s, c) => s.Quotes = c, (s, c) => s.Underline = c,
            (s, c) => s.DottedUnderline = c, (s, c) => s.Box = c, (s, c) => s.Circle = c, (s, c) => s.MarginLine = c,
        ];

        foreach (var set in marks)
        {
            foreach (var color in new[] { "#FF0000", "#ff00", "#ff0000\n", "red;", "Yellow", "" })
            {
                var request = new CreateColorStyleRequest { Name = "Engel", Bold = true };
                set(request, color);
                StyleIsValid(request).ShouldBeFalse();
            }

            var own = new CreateColorStyleRequest { Name = "Engel" };
            set(own, "#ff0000");
            StyleIsValid(own).ShouldBeTrue();
        }
    }

    [Fact]
    public void Double_quotes_need_a_colour_for_the_quotes()
    {
        StyleIsValid(new CreateColorStyleRequest { Name = "Rede", Bold = true, QuotesDouble = true }).ShouldBeFalse();
        StyleIsValid(new CreateColorStyleRequest { Name = "Rede", Quotes = "red", QuotesDouble = true }).ShouldBeTrue();
    }

    [Fact]
    public void Deleting_a_style_moves_the_tags_or_deletes_them_but_not_both()
    {
        var validator = new DeleteColorStyleRequestValidator();

        validator.Validate(new DeleteColorStyleRequest { MoveTo = 2, WithTags = true }).IsValid.ShouldBeFalse();
        validator.Validate(new DeleteColorStyleRequest { MoveTo = 2 }).IsValid.ShouldBeTrue();
        validator.Validate(new DeleteColorStyleRequest { WithTags = true }).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true, null, false)]
    [InlineData(true, " ", false)]
    [InlineData(true, "Grund", true)]
    [InlineData(false, null, true)]
    public void Hiding_a_layer_needs_a_reason(bool hidden, string? reason, bool valid) =>
        new SetColorLayerHiddenRequestValidator().Validate(new SetColorLayerHiddenRequest { Id = 1, Hidden = hidden, Reason = reason }).IsValid.ShouldBe(valid);
}
