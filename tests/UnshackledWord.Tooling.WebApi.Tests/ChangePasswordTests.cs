using System.Security.Claims;
using Dapper;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using UnshackledWord.Domain.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Auth;
using Db = UnshackledWord.Tooling.WebApi.Tests.UserAdminDatabaseTests;
using ChangePassword = UnshackledWord.Tooling.WebApi.Endpoints.Auth.ChangePassword;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>The logged-in change-password endpoint against a real Postgres (setup: <see cref="UserAdminDatabaseTests"/>).</summary>
public class ChangePasswordTests
{
    private const string OldPassword = "correct horse battery staple";
    private const string NewPassword = "another long passphrase";

    private static async Task<int> NewMemberAsync(Db.TestFactory factory, bool withPassword)
    {
        var id = await Db.CreateUserAsync(factory, ["user"]);
        using var connection = await factory.CreateDbConnectionAsync();
        await connection.ExecuteAsync(
            """
            UPDATE "unshackled-word"."Users"
            SET "EmailVerifiedAt" = now(), "PasswordHash" = @hash
            WHERE "Id" = @id
            """,
            new { id, hash = withPassword ? new BCryptPasswordHasher().Hash(OldPassword) : null });
        return id;
    }

    private static (ChangePassword.Endpoint Endpoint, DefaultHttpContext Context) Create(Db.TestFactory factory, int userId)
    {
        var repository = new AuthRepository(factory);
        DefaultHttpContext? captured = null;
        var endpoint = FastEndpoints.Factory.Create<ChangePassword.Endpoint>(
            ctx =>
            {
                ctx.RequestServices = new ServiceCollection()
                    .AddLogging()
                    .AddOptions()
                    .AddAuthentication().AddCookie().Services
                    .AddSingleton<IAuthRepository>(repository)
                    .BuildServiceProvider();
                ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "test"));
                ctx.Response.Body = new MemoryStream();
                captured = ctx;
            },
            repository, new BCryptPasswordHasher(), new SessionSignIn());
        return (endpoint, captured!);
    }

    private static async Task<string?> HashOfAsync(Db.TestFactory factory, int id)
    {
        using var connection = await factory.CreateDbConnectionAsync();
        return await connection.ExecuteScalarAsync<string?>("""SELECT "PasswordHash" FROM "unshackled-word"."Users" WHERE "Id" = @id""", new { id });
    }

    [Fact]
    public async Task WrongCurrentPassword_Is400OnCurrentPassword_AndChangesNothing()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(Db.ConnectionString), $"{Db.EnvVar} is not set.");
        var factory = new Db.TestFactory(Db.ConnectionString!);
        var id = await NewMemberAsync(factory, withPassword: true);
        var auth = new AuthRepository(factory);
        var stamp = await auth.GetSecurityStampAsync(id, default);
        var hash = await HashOfAsync(factory, id);

        var (endpoint, context) = Create(factory, id);
        await endpoint.HandleAsync(new ChangePasswordRequest { CurrentPassword = "wrong password", NewPassword = NewPassword }, default);

        context.Response.StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
        endpoint.ValidationFailures.ShouldContain(f => f.PropertyName == nameof(ChangePasswordRequest.CurrentPassword));
        (await auth.GetSecurityStampAsync(id, default)).ShouldBe(stamp);
        (await HashOfAsync(factory, id)).ShouldBe(hash);
    }

    [Fact]
    public async Task CorrectCurrentPassword_Is204_SwapsHash_AndRotatesStamp()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(Db.ConnectionString), $"{Db.EnvVar} is not set.");
        var factory = new Db.TestFactory(Db.ConnectionString!);
        var id = await NewMemberAsync(factory, withPassword: true);
        var auth = new AuthRepository(factory);
        var stampBefore = await auth.GetSecurityStampAsync(id, default);

        var (endpoint, context) = Create(factory, id);
        await endpoint.HandleAsync(new ChangePasswordRequest { CurrentPassword = OldPassword, NewPassword = NewPassword }, default);

        context.Response.StatusCode.ShouldBe(StatusCodes.Status204NoContent);
        var hasher = new BCryptPasswordHasher();
        var hash = (await HashOfAsync(factory, id))!;
        hasher.Verify(OldPassword, hash).ShouldBeFalse();
        hasher.Verify(NewPassword, hash).ShouldBeTrue();
        (await auth.GetSecurityStampAsync(id, default)).ShouldNotBe(stampBefore);
        context.Response.Headers.SetCookie.ToString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task AccountWithoutPassword_SetsOneWithoutCurrentPassword()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(Db.ConnectionString), $"{Db.EnvVar} is not set.");
        var factory = new Db.TestFactory(Db.ConnectionString!);
        var id = await NewMemberAsync(factory, withPassword: false);

        var (endpoint, context) = Create(factory, id);
        await endpoint.HandleAsync(new ChangePasswordRequest { CurrentPassword = "", NewPassword = NewPassword }, default);

        context.Response.StatusCode.ShouldBe(StatusCodes.Status204NoContent);
        new BCryptPasswordHasher().Verify(NewPassword, (await HashOfAsync(factory, id))!).ShouldBeTrue();
    }
}
