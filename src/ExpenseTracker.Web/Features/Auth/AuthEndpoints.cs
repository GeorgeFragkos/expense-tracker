using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Web.Features.Auth;

/// <summary>First-time setup, login and logout.</summary>
public static class AuthEndpoints
{
    // A fixed ID means the database itself allows only one owner.
    private const string OwnerId = "owner";

    /// <summary>Adds the sign-in endpoints.</summary>
    public static void MapAuth(this IEndpointRouteBuilder api)
    {
        var auth = api.MapGroup("/auth");
        auth.MapGet("/state", GetStateAsync).AllowAnonymous();
        auth.MapPost("/setup", SetUpAsync).AllowAnonymous().RequireRateLimiting(AuthSetup.SignInLimit);
        auth.MapPost("/login", LoginAsync).AllowAnonymous().RequireRateLimiting(AuthSetup.SignInLimit);
        auth.MapPost("/logout", LogoutAsync);
    }

    private static async Task<Ok<AuthState>> GetStateAsync(
        ClaimsPrincipal user, AppDbContext db, IConfiguration configuration, CancellationToken cancellationToken)
    {
        var needsSetup = AllowsReset(configuration) || !await db.Users.AnyAsync(cancellationToken);
        return TypedResults.Ok(new AuthState(needsSetup, user.Identity?.IsAuthenticated is true));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> SetUpAsync(
        SetupRequest request,
        AppDbContext db,
        UserManager<IdentityUser> users,
        SignInManager<IdentityUser> signIn,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (!IsSetupCode(request.Code, configuration["Setup:Code"]))
        {
            return Problem("The setup code is wrong.", StatusCodes.Status403Forbidden);
        }

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(request.TimeZoneId, out _))
        {
            return Problem("Your time zone was not recognised.", StatusCodes.Status400BadRequest);
        }

        // SQLite allows one writer at a time, so a second setup waits here and then finds the owner.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var owner = await users.FindByIdAsync(OwnerId);
        if (owner is not null && !AllowsReset(configuration))
        {
            return Problem("The app is already set up. Log in instead.", StatusCodes.Status409Conflict);
        }

        IdentityResult result;
        if (owner is null)
        {
            owner = new IdentityUser { Id = OwnerId, UserName = OwnerId, Email = request.Email };
            result = await users.CreateAsync(owner, request.Password);
        }
        else
        {
            // Changing the password also ends every older session.
            owner.Email = request.Email;
            owner.LockoutEnd = null;
            owner.AccessFailedCount = 0;
            await users.RemovePasswordAsync(owner);
            result = await users.AddPasswordAsync(owner, request.Password);
        }

        if (!result.Succeeded)
        {
            return Problem(string.Join(" ", result.Errors.Select(e => e.Description)), StatusCodes.Status400BadRequest);
        }

        await db.Settings.ExecuteUpdateAsync(s => s.SetProperty(x => x.TimeZoneId, request.TimeZoneId), cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await signIn.SignInAsync(owner, isPersistent: true);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> LoginAsync(
        LoginRequest request, UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn)
    {
        var owner = await users.FindByEmailAsync(request.Email);
        if (owner is null)
        {
            // Do the same slow work as for a real account, so the response time does not reveal the email.
            users.PasswordHasher.HashPassword(new IdentityUser(), request.Password);
        }
        else if ((await signIn.PasswordSignInAsync(owner, request.Password, isPersistent: true, lockoutOnFailure: true)).Succeeded)
        {
            return TypedResults.NoContent();
        }

        return Problem(
            "The email or password is wrong. After 5 wrong tries, login is blocked for 15 minutes.",
            StatusCodes.Status401Unauthorized);
    }

    private static async Task<NoContent> LogoutAsync(SignInManager<IdentityUser> signIn)
    {
        await signIn.SignOutAsync();
        return TypedResults.NoContent();
    }

    private static bool AllowsReset(IConfiguration configuration) => configuration.GetValue<bool>("Setup:AllowReset");

    /// <summary>Compares hashes in constant time, so the response time reveals nothing about the code.</summary>
    private static bool IsSetupCode(string given, string? expected) =>
        !string.IsNullOrWhiteSpace(expected)
        && CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(given)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));

    private static ProblemHttpResult Problem(string detail, int status) => TypedResults.Problem(detail, statusCode: status);
}
