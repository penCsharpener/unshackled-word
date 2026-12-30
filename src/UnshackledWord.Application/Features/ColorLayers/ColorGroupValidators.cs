using FluentValidation;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Application.Features.ColorLayers;

public sealed class SaveColorGroupRequestValidator : AbstractValidator<SaveColorGroupRequest>
{
    public SaveColorGroupRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(ColorGroupLimits.Name);
        RuleFor(x => x.Description).MaximumLength(ColorGroupLimits.Description);
        RuleForEach(x => x.Keys).Must(k => ColorRuleMatcher.NormalizeKey(k) is not null).WithMessage("'{PropertyValue}' is not a Strong's number.");
        RuleFor(x => x.Keys.Count).LessThanOrEqualTo(ColorGroupLimits.Keys).WithName("keys")
            .WithMessage($"At most {ColorGroupLimits.Keys} Strong's numbers per group.");
    }
}
