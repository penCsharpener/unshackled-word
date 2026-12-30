using FluentValidation;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Application.Features.ColorLayers;

/// <summary>What a rule names: known classes, Strong's keys, at least one target.</summary>
public sealed class ColorRuleTargetsValidator : AbstractValidator<ColorRuleTargets>
{
    public ColorRuleTargetsValidator()
    {
        RuleForEach(x => x.WordClasses).Must(c => ColorWordClasses.All.Contains(c))
            .WithMessage("'{PropertyValue}' is not a word class (" + string.Join(", ", ColorWordClasses.All) + ").");
        RuleForEach(x => x.Keys).Must(k => ColorRuleMatcher.NormalizeKey(k) is not null).WithMessage(NoKey);
        RuleForEach(x => x.ExcludedKeys).Must(k => ColorRuleMatcher.NormalizeKey(k) is not null).WithMessage(NoKey);
        RuleFor(x => x).Must(x => x.Keys.Count > 0 || x.WordClasses.Count > 0 || x.GroupIds.Count > 0).WithName("targets")
            .WithMessage("A rule needs a Strong's number, a word group or a word class.");
        RuleFor(x => x).Must(x => x.Keys.Count + x.ExcludedKeys.Count <= ColorLayerLimits.KeysPerBulkTag).WithName("keys")
            .WithMessage($"At most {ColorLayerLimits.KeysPerBulkTag} Strong's numbers per rule.");
        RuleFor(x => x.GroupIds.Count).LessThanOrEqualTo(ColorGroupLimits.PerBulkTag).WithName("groupIds")
            .WithMessage($"At most {ColorGroupLimits.PerBulkTag} word groups per rule.");
    }

    private const string NoKey = "'{PropertyValue}' is not a Strong's number.";
}

public sealed class SaveColorBulkTagRequestValidator : AbstractValidator<SaveColorBulkTagRequest>
{
    public SaveColorBulkTagRequestValidator()
    {
        Include(new ColorRuleTargetsValidator());
        RuleFor(x => x.SortOrder).InclusiveBetween(0, short.MaxValue);
    }
}

public sealed class CreateColorBulkTagRequestValidator : AbstractValidator<CreateColorBulkTagRequest>
{
    public CreateColorBulkTagRequestValidator()
    {
        Include(new SaveColorBulkTagRequestValidator());
        RuleFor(x => x.Exceptions.Count).LessThanOrEqualTo(ColorLayerLimits.ExceptionsPerRequest);
    }
}

public sealed class PreviewColorBulkTagRequestValidator : AbstractValidator<PreviewColorBulkTagRequest>
{
    public PreviewColorBulkTagRequestValidator()
    {
        Include(new ColorRuleTargetsValidator());
        RuleFor(x => x.Page).InclusiveBetween(1, 100_000);
        RuleFor(x => x.Book).InclusiveBetween(1, 66);
        RuleFor(x => x.Exceptions.Count).LessThanOrEqualTo(ColorLayerLimits.ExceptionsPerRequest);
        RuleFor(x => x.LayerId).NotNull().When(x => x.BulkTagId is not null);
    }
}
