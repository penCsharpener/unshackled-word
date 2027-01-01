using FluentValidation;
using UnshackledWord.Application.Features.Dashboard;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>A new reading. Whether the pages lie in the book is checked with the book (<see cref="ReadingRules"/>).</summary>
public sealed class CreateReadingRequestValidator : AbstractValidator<CreateReadingRequest>
{
    public CreateReadingRequestValidator(Func<string, CancellationToken, Task<bool>> databaseKnows)
    {
        RuleFor(x => x.State)
            .Must(state => state is null or ReadingStates.Open or ReadingStates.Finished)
            .WithErrorCode(LibraryErrorCodes.State);
        RuleFor(x => x.FromPage)
            .InclusiveBetween(1, LibraryRules.MaxPage)
            .WithErrorCode(LibraryErrorCodes.Pages);
        RuleFor(x => x.ToPage)
            .InclusiveBetween(1, LibraryRules.MaxPage)
            .WithErrorCode(LibraryErrorCodes.Pages);
        RuleFor(x => x.TimeZone).KnownTimeZone(databaseKnows);
    }
}

/// <summary>A change of a reading: range and state are required, the due date is not.</summary>
public sealed class UpdateReadingRequestValidator : AbstractValidator<UpdateReadingRequest>
{
    public UpdateReadingRequestValidator(Func<string, CancellationToken, Task<bool>> databaseKnows)
    {
        RuleFor(x => x.State)
            .Must(ReadingStates.IsKnown)
            .WithErrorCode(LibraryErrorCodes.State);
        RuleFor(x => x.FromPage)
            .NotNull().WithErrorCode(LibraryErrorCodes.Pages)
            .InclusiveBetween(1, LibraryRules.MaxPage).WithErrorCode(LibraryErrorCodes.Pages);
        RuleFor(x => x.ToPage)
            .NotNull().WithErrorCode(LibraryErrorCodes.Pages)
            .InclusiveBetween(1, LibraryRules.MaxPage).WithErrorCode(LibraryErrorCodes.Pages);
        RuleFor(x => x.TimeZone).KnownTimeZone(databaseKnows);
    }
}

public sealed class ListReadingsRequestValidator : AbstractValidator<ListReadingsRequest>
{
    public ListReadingsRequestValidator(Func<string, CancellationToken, Task<bool>> databaseKnows)
    {
        RuleFor(x => x.State)
            .Must(state => LibraryText.Clean(state) is not { } filter || ReadingStates.IsKnown(filter))
            .WithErrorCode(LibraryErrorCodes.State);
        RuleFor(x => x.TimeZone).KnownTimeZone(databaseKnows);
    }
}

public sealed class GetReadingRequestValidator : AbstractValidator<GetReadingRequest>
{
    public GetReadingRequestValidator(Func<string, CancellationToken, Task<bool>> databaseKnows)
    {
        RuleFor(x => x.TimeZone).KnownTimeZone(databaseKnows);
    }
}

/// <summary>A page range to record. Whether it lies in the reading and the day is not in the future is checked with the reading.</summary>
public sealed class ReadingEntryRequestValidator : AbstractValidator<ReadingEntryRequest>
{
    public ReadingEntryRequestValidator(Func<string, CancellationToken, Task<bool>> databaseKnows)
    {
        RuleFor(x => x.FromPage)
            .NotNull().WithErrorCode(LibraryErrorCodes.Pages)
            .InclusiveBetween(1, LibraryRules.MaxPage).WithErrorCode(LibraryErrorCodes.Pages);
        RuleFor(x => x.ToPage)
            .NotNull().WithErrorCode(LibraryErrorCodes.Pages)
            .InclusiveBetween(1, LibraryRules.MaxPage).WithErrorCode(LibraryErrorCodes.Pages)
            .Must((request, to) => to is null || request.FromPage is null || to >= request.FromPage).WithErrorCode(LibraryErrorCodes.Pages);
        RuleFor(x => x.ReadOn)
            .Must((request, day) => day is null == (request.Before == true))
            .WithErrorCode(LibraryErrorCodes.ReadOn);
        RuleFor(x => x.TimeZone).KnownTimeZone(databaseKnows);
    }
}

public sealed class DeleteReadingEntryRequestValidator : AbstractValidator<DeleteReadingEntryRequest>
{
    public DeleteReadingEntryRequestValidator(Func<string, CancellationToken, Task<bool>> databaseKnows)
    {
        RuleFor(x => x.TimeZone).KnownTimeZone(databaseKnows);
    }
}

internal static class ReadingValidationRules
{
    /// <summary>The same rule as for the dashboard: an IANA name the database knows.</summary>
    public static void KnownTimeZone<T>(this IRuleBuilderInitial<T, string?> rule, Func<string, CancellationToken, Task<bool>> databaseKnows) => rule
        .Cascade(CascadeMode.Stop)
        .NotEmpty().WithErrorCode(LibraryErrorCodes.TimeZone)
        .Must(name => GetActivityRequestValidator.IsIana(name!)).WithErrorCode(LibraryErrorCodes.TimeZone)
        .MustAsync((name, token) => databaseKnows(name!, token)).WithErrorCode(LibraryErrorCodes.TimeZone);
}
