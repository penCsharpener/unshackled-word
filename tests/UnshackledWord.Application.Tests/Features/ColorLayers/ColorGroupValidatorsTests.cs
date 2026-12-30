using Shouldly;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using Xunit;

namespace UnshackledWord.Application.Tests.Features.ColorLayers;

public sealed class ColorGroupValidatorsTests
{
    private static bool IsValid(string name, params string[] keys) =>
        new SaveColorGroupRequestValidator().Validate(new SaveColorGroupRequest { Name = name, Keys = [.. keys] }).IsValid;

    [Fact]
    public void A_group_needs_a_name_and_only_strongs_numbers()
    {
        IsValid("Flüche").ShouldBeTrue();
        IsValid("Flüche", "H0779", "G0266").ShouldBeTrue();
        IsValid(" ").ShouldBeFalse();
        IsValid(new string('a', ColorGroupLimits.Name + 1)).ShouldBeFalse();
        IsValid("Flüche", "Fluch").ShouldBeFalse();
    }
}
