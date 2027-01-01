using FluentValidation;
using UnshackledWord.Domain.WebApi.Dashboard;

namespace UnshackledWord.Application.Features.Dashboard;

public sealed class GetActivityRequestValidator : AbstractValidator<GetActivityRequest>
{
    public const string UnknownTimeZone = "Unknown time zone; send an IANA name like Europe/Berlin.";

    public GetActivityRequestValidator(Func<string, CancellationToken, Task<bool>> databaseKnows)
    {
        RuleFor(x => x.TimeZone)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .MaximumLength(64)
            .Must(name => IsIana(name!)).WithMessage(UnknownTimeZone)
            .MustAsync((name, token) => databaseKnows(name!, token)).WithMessage(UnknownTimeZone);
    }

    /// <summary>Windows names ("W. Europe Standard Time") and offsets ("+02:00") are refused.</summary>
    internal static bool IsIana(string name) => TimeZoneInfo.TryFindSystemTimeZoneById(name, out var zone) && zone.HasIanaId;
}
