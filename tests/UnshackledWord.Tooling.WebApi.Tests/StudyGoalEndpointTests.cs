using System.Security.Claims;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Shouldly;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Application.Features.Dashboard;
using UnshackledWord.Domain.WebApi.Books;
using Xunit;
using CreateGoal = UnshackledWord.Tooling.WebApi.Endpoints.Books.StudyGoals.Create.Endpoint;
using DeleteGoal = UnshackledWord.Tooling.WebApi.Endpoints.Books.StudyGoals.Delete.Endpoint;
using GetGoal = UnshackledWord.Tooling.WebApi.Endpoints.Books.StudyGoals.Get.Endpoint;
using UpdateGoal = UnshackledWord.Tooling.WebApi.Endpoints.Books.StudyGoals.Update.Endpoint;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0047.7: how the study goal endpoints answer. The login is covered by <see cref="LibraryEndpointTests"/>.</summary>
public class StudyGoalEndpointTests
{
    private readonly IStudyGoalRepository _repository = Substitute.For<IStudyGoalRepository>();

    private static Action<DefaultHttpContext> As(string? role) => context =>
    {
        List<Claim> claims = [new(ClaimTypes.NameIdentifier, "5")];
        if (role is not null) claims.Add(new Claim(ClaimTypes.Role, role));
        context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test", ClaimTypes.Name, ClaimTypes.Role));
    };

    private StudyGoalService Goals()
    {
        var timeZones = Substitute.For<IActivityRepository>();
        timeZones.TimeZoneExistsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);

        return new StudyGoalService(_repository, Substitute.For<IReadingRepository>(), timeZones, TimeProvider.System);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static UpdateStudyGoalRequest Change() =>
        new() { Id = 3, Name = "G", DueDate = new DateOnly(2027, 2, 1), State = "open", BookIds = [1], TimeZone = "Europe/Berlin" };

    /// <summary>No view for maintainers: the repository is asked for the caller's own goal only.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(AppRoles.Maintainer)]
    [InlineData(AppRoles.Admin)]
    public async Task A_foreign_goal_is_404_for_everybody(string? role)
    {
        _repository.UpdateAsync(default, default, default!, default!, default, default)
            .ReturnsForAnyArgs(new StudyGoalWrite(StudyGoalWriteStatus.NotFound));
        var get = Factory.Create<GetGoal>(As(role), Goals());
        var update = Factory.Create<UpdateGoal>(As(role), Goals());
        var delete = Factory.Create<DeleteGoal>(As(role), Goals());

        await get.HandleAsync(new GetStudyGoalRequest { Id = 3, TimeZone = "Europe/Berlin" }, Ct);
        await update.HandleAsync(Change(), Ct);
        await delete.HandleAsync(new StudyGoalIdRequest { Id = 3 }, Ct);

        get.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
        update.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
        delete.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
        await _repository.Received(1).GetAsync(5, 3, Arg.Any<CancellationToken>());
        await _repository.Received(1).DeleteAsync(5, 3, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(StudyGoalWriteStatus.Ok, 201)]
    [InlineData(StudyGoalWriteStatus.UnknownBook, 400)]
    public async Task A_new_goal_gets_its_status(StudyGoalWriteStatus result, int expected)
    {
        var goal = new StoredStudyGoal(3, "G", new DateOnly(2027, 2, 1), "open", DateTimeOffset.UnixEpoch, []);
        _repository.CreateAsync(default, default!, default!, default, default)
            .ReturnsForAnyArgs(new StudyGoalWrite(result, result == StudyGoalWriteStatus.Ok ? goal : null));
        var endpoint = Factory.Create<CreateGoal>(As(null), Goals());

        await endpoint.HandleAsync(
            new CreateStudyGoalRequest { Name = "G", DueDate = new DateOnly(2027, 2, 1), BookIds = [1], TimeZone = "Europe/Berlin" }, Ct);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(expected);
    }

    [Fact]
    public async Task A_closed_goal_is_409_and_a_deleted_one_204()
    {
        _repository.UpdateAsync(default, default, default!, default!, default, default)
            .ReturnsForAnyArgs(new StudyGoalWrite(StudyGoalWriteStatus.Closed));
        _repository.DeleteAsync(default, default, default).ReturnsForAnyArgs(true);
        var update = Factory.Create<UpdateGoal>(As(null), Goals());
        var delete = Factory.Create<DeleteGoal>(As(null), Goals());

        await update.HandleAsync(Change(), Ct);
        await delete.HandleAsync(new StudyGoalIdRequest { Id = 3 }, Ct);

        update.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
        delete.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status204NoContent);
    }
}
