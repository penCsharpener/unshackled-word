using FluentValidation;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

public static class StudyGoalRules
{
    public const int MaxName = 120;
    public const int MaxBooks = 50;
}

public sealed class CreateStudyGoalRequestValidator : AbstractValidator<CreateStudyGoalRequest>
{
    public CreateStudyGoalRequestValidator(Func<string, CancellationToken, Task<bool>> databaseKnows)
    {
        RuleFor(x => x.Name)
            .Must(name => LibraryText.Required(name, StudyGoalRules.MaxName))
            .WithErrorCode(LibraryErrorCodes.Name);
        RuleFor(x => x.DueDate).NotNull().WithErrorCode(LibraryErrorCodes.DueDate);
        RuleFor(x => x.BookIds)
            .Cascade(CascadeMode.Stop)
            .Must(ids => ids is { Count: > 0 and <= StudyGoalRules.MaxBooks }).WithErrorCode(LibraryErrorCodes.Books)
            .Must(ids => ids!.Distinct().Count() == ids!.Count).WithErrorCode(LibraryErrorCodes.DuplicateBook);
        RuleFor(x => x.TimeZone).KnownTimeZone(databaseKnows);
    }
}

/// <summary>As for a new goal, with a state. Whether an empty list of books is allowed is checked with the goal.</summary>
public sealed class UpdateStudyGoalRequestValidator : AbstractValidator<UpdateStudyGoalRequest>
{
    public UpdateStudyGoalRequestValidator(Func<string, CancellationToken, Task<bool>> databaseKnows)
    {
        RuleFor(x => x.Name)
            .Must(name => LibraryText.Required(name, StudyGoalRules.MaxName))
            .WithErrorCode(LibraryErrorCodes.Name);
        RuleFor(x => x.DueDate).NotNull().WithErrorCode(LibraryErrorCodes.DueDate);
        RuleFor(x => x.State).Must(ReadingStates.IsKnown).WithErrorCode(LibraryErrorCodes.State);
        RuleFor(x => x.BookIds)
            .Cascade(CascadeMode.Stop)
            .Must(ids => ids is { Count: <= StudyGoalRules.MaxBooks }).WithErrorCode(LibraryErrorCodes.Books)
            .Must(ids => ids!.Distinct().Count() == ids!.Count).WithErrorCode(LibraryErrorCodes.DuplicateBook);
        RuleFor(x => x.TimeZone).KnownTimeZone(databaseKnows);
    }
}

public sealed class ListStudyGoalsRequestValidator : AbstractValidator<ListStudyGoalsRequest>
{
    public ListStudyGoalsRequestValidator(Func<string, CancellationToken, Task<bool>> databaseKnows)
    {
        RuleFor(x => x.State)
            .Must(state => LibraryText.Clean(state) is not { } filter || ReadingStates.IsKnown(filter))
            .WithErrorCode(LibraryErrorCodes.State);
        RuleFor(x => x.TimeZone).KnownTimeZone(databaseKnows);
    }
}

public sealed class GetStudyGoalRequestValidator : AbstractValidator<GetStudyGoalRequest>
{
    public GetStudyGoalRequestValidator(Func<string, CancellationToken, Task<bool>> databaseKnows)
    {
        RuleFor(x => x.TimeZone).KnownTimeZone(databaseKnows);
    }
}
