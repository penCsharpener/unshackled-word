using System.Security.Claims;
using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.RateLimiting;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Auth.ChangePassword;

[RequiresLogin]
[RateLimitGroup(RateLimitGroups.Auth)]
public sealed class Endpoint : Endpoint<ChangePasswordRequest>
{
    private readonly IAuthRepository _repository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly SessionSignIn _sessionSignIn;

    public Endpoint(IAuthRepository repository, IPasswordHasher passwordHasher, SessionSignIn sessionSignIn)
    {
        _repository = repository;
        _passwordHasher = passwordHasher;
        _sessionSignIn = sessionSignIn;
    }

    public override void Configure()
    {
        Post("change-password");
        Group<RouteGroupConfig>();
        Throttle(hitLimit: 10, durationSeconds: 60, headerName: null);
        Description(b => b.Produces(204).ProducesProblem(400));
        Summary(s =>
        {
            s.Summary = "Changes the caller's own password and signs out every other session.";
            s[400] = "Validation error; a wrong current password is reported on currentPassword (never 401).";
        });
    }

    public override async Task HandleAsync(ChangePasswordRequest req, CancellationToken ct)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await _repository.FindByIdAsync(userId, ct);

        if (user is null || user.IsDeactivated)
        {
            await Send.UnauthorizedAsync(ct);
            return;
        }

        // An account without a password (passkey or magic link only) just sets one; nothing to verify.
        if (user.PasswordHash is not null && !_passwordHasher.Verify(req.CurrentPassword, user.PasswordHash))
        {
            AddError(r => r.CurrentPassword, "The current password is wrong.");
            await Send.ErrorsAsync(cancellation: ct);
            return;
        }

        var newStamp = await _repository.ChangePasswordAsync(user.Id, _passwordHasher.Hash(req.NewPassword), ct);

        // The new stamp ends every session including this cookie; sign the caller in again so only the other sessions die.
        await _sessionSignIn.SignInAsync(HttpContext, user.Id, user.Email, user.DisplayName, newStamp, user.Roles);
        await Send.NoContentAsync(ct);
    }
}

public sealed class ChangePasswordValidator : Validator<ChangePasswordRequest>
{
    public ChangePasswordValidator()
    {
        Include(new ChangePasswordRequestValidator());
    }
}
