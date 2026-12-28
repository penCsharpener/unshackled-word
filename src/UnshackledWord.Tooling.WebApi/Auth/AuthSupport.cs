using System.Security.Claims;
using UnshackledWord.Application.Features.Auth;

namespace UnshackledWord.Tooling.WebApi.Auth;

/// <summary>Claim types beyond the standard ones, embedded in the session cookie at login.</summary>
public static class AppClaimTypes
{
    public const string DisplayName = "display_name";

    /// <summary>The user's <c>SecurityStamp</c> at login time; checked against the DB value on every authenticated request.</summary>
    public const string SecurityStamp = "security_stamp";
}

/// <summary>The sign-in answer for a deactivated account: 403 problem details with the top-level <c>code</c> <c>account_deactivated</c> (the frontend shows "Konto deaktiviert").</summary>
public static class AuthProblems
{
    public const string AccountDeactivated = "account_deactivated";

    public static IResult DeactivatedAccount() =>
        Results.Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: AccountDeactivated,
            extensions: new Dictionary<string, object?> { ["code"] = AccountDeactivated });
}

/// <summary>Marks an endpoint that requires a signed-in user. Every other endpoint is anonymous by default (see Program.cs).</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class RequiresLoginAttribute : Attribute;

/// <summary>Bound from the "App" section of appsettings.json.</summary>
public sealed class AppOptions
{
    /// <summary>Base URL of the frontend: links in emails and the WebAuthn origin are derived from it.</summary>
    public string FrontendBaseUrl { get; set; } = "http://localhost:5173";

    /// <summary>Whether the session cookie gets the Secure attribute. Default true; plain-HTTP dev opts out.</summary>
    public bool RequireSecureCookies { get; set; } = true;
}

/// <summary>Bound from the "Email" section of appsettings.json.</summary>
public sealed class EmailOptions
{
    public string SmtpHost { get; set; } = string.Empty;
    public int SmtpPort { get; set; }
    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = string.Empty;

    /// <summary>MailKit SecureSocketOptions name: None (Mailpit only), StartTls (default), SslOnConnect or Auto.</summary>
    public string Security { get; set; } = "StartTls";

    /// <summary>Empty means no SMTP AUTH (Mailpit).</summary>
    public string Username { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 30;
}

public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string password, string hash);
}

/// <summary>BCrypt.Net-Next's SHA384-prehashed "enhanced" variant (avoids the 72-byte truncation).</summary>
public sealed class BCryptPasswordHasher : IPasswordHasher
{
    public string Hash(string password) => BCrypt.Net.BCrypt.EnhancedHashPassword(password);

    public bool Verify(string password, string hash) => BCrypt.Net.BCrypt.EnhancedVerify(password, hash);
}

public static class ClaimsPrincipalExtensions
{
    /// <summary>True for Admin and Maintainer: the roles that may write (mirror of <c>hasWriteRole</c> in the frontend).</summary>
    public static bool HasWriteRole(this ClaimsPrincipal user) => user.IsInRole(AppRoles.Admin) || user.IsInRole(AppRoles.Maintainer);

    /// <summary>The roles of <see cref="MaySeeLxxEquivalents"/> for an endpoint that returns nothing but LXX equivalents.</summary>
    public static readonly string[] LxxEquivalentRoles = [AppRoles.Admin, AppRoles.Maintainer];

    /// <summary>
    /// Who gets the LXX equivalents (roadmap 0043): Admin/Maintainer until the hand check of the sample is done. The only place that decides it on the
    /// server, so opening them to everyone (0043.7a) is one change here.
    /// </summary>
    public static bool MaySeeLxxEquivalents(this ClaimsPrincipal user) => LxxEquivalentRoles.Any(user.IsInRole);
}
