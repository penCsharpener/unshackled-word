using FluentValidation;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Application.Features.ColorLayers;

public sealed class CreateColorLayerRequestValidator : AbstractValidator<CreateColorLayerRequest>
{
    public CreateColorLayerRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(ColorLayerLimits.LayerName);
        RuleFor(x => x.Description).MaximumLength(ColorLayerLimits.LayerDescription);
        RuleFor(x => x.Cc0).Equal(true).WithMessage("A layer is public and CC0: confirm with cc0 = true.");
    }
}

public sealed class UpdateColorLayerRequestValidator : AbstractValidator<UpdateColorLayerRequest>
{
    public UpdateColorLayerRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(ColorLayerLimits.LayerName);
        RuleFor(x => x.Description).MaximumLength(ColorLayerLimits.LayerDescription);
    }
}

/// <summary>Name, order and marks of a style: at least one mark, only known colours, double quotes only with quotes.</summary>
public sealed class SaveColorStyleRequestValidator : AbstractValidator<SaveColorStyleRequest>
{
    public SaveColorStyleRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(ColorLayerLimits.StyleName);
        RuleFor(x => x.SortOrder).InclusiveBetween(0, short.MaxValue);

        RuleFor(x => x.Background).Must(BeAColor).WithMessage(UnknownColor);
        RuleFor(x => x.Brackets).Must(BeAColor).WithMessage(UnknownColor);
        RuleFor(x => x.Quotes).Must(BeAColor).WithMessage(UnknownColor);
        RuleFor(x => x.Underline).Must(BeAColor).WithMessage(UnknownColor);
        RuleFor(x => x.DottedUnderline).Must(BeAColor).WithMessage(UnknownColor);
        RuleFor(x => x.Box).Must(BeAColor).WithMessage(UnknownColor);
        RuleFor(x => x.Circle).Must(BeAColor).WithMessage(UnknownColor);
        RuleFor(x => x.MarginLine).Must(BeAColor).WithMessage(UnknownColor);

        RuleFor(x => x.QuotesDouble).Equal(false).When(x => x.Quotes is null).WithMessage("quotesDouble needs a colour in quotes.");
        RuleFor(x => x).Must(HaveAMark).WithName("marks").WithMessage("A style needs at least one mark.");
    }

    private static readonly string UnknownColor = "'{PropertyValue}' is not a colour (" + string.Join(", ", ColorNames.All) + ").";

    private static bool BeAColor(string? value) => value is null || ColorNames.All.Contains(value);

    private static bool HaveAMark(ColorMarks marks) =>
        marks.Bold || marks.Italic
        || new[] { marks.Background, marks.Brackets, marks.Quotes, marks.Underline, marks.DottedUnderline, marks.Box, marks.Circle, marks.MarginLine }.Any(c => c is not null);
}

public sealed class DeleteColorStyleRequestValidator : AbstractValidator<DeleteColorStyleRequest>
{
    public DeleteColorStyleRequestValidator()
    {
        RuleFor(x => x.WithTags).Equal(false).When(x => x.MoveTo is not null).WithMessage("Give either moveTo or withTags, not both.");
    }
}
