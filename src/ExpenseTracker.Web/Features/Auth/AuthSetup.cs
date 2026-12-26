using System.Threading.RateLimiting;
using ExpenseTracker.Web.Data;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;

namespace ExpenseTracker.Web.Features.Auth;

/// <summary>Sets up sign-in for the one owner of the app.</summary>
public static class AuthSetup
{
    /// <summary>The rate limit for setup and login.</summary>
    public const string SignInLimit = "sign-in";

    /// <summary>The rate limit for payments from the shortcut.</summary>
    public const string CaptureLimit = "capture";

    /// <summary>Adds the owner's account, the sign-in cookie and the limits on guessing.</summary>
    public static void AddOwnerSignIn(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddIdentityCore<IdentityUser>(options =>
            {
                // Length protects better than forced symbols.
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager();

        // Check the session on every request, so a new password signs out other devices at once.
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);

        services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddIdentityCookies(cookies => cookies.ApplicationCookie!.Configure(options =>
            {
                // Strict stops other sites from sending this cookie. The API also accepts only JSON,
                // which other sites cannot post, so it needs no anti-forgery tokens.
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.Name = "__Host-expenses";
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.ExpireTimeSpan = TimeSpan.FromDays(30);

                // The app shows its own login screen, so answer with a status instead of a redirect.
                options.Events.OnRedirectToLogin = context => SetStatus(context.Response, StatusCodes.Status401Unauthorized);
                options.Events.OnRedirectToAccessDenied = context => SetStatus(context.Response, StatusCodes.Status403Forbidden);
            }));

        services.AddAuthorization();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            LimitEachAddress(SignInLimit, timesPerMinute: 10);
            LimitEachAddress(CaptureLimit, timesPerMinute: 30);

            void LimitEachAddress(string policy, int timesPerMinute) =>
                options.AddPolicy(policy, context => RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = timesPerMinute, Window = TimeSpan.FromMinutes(1) }));
        });

        // Azure passes the visitor's address in a header. Without it, all visitors would share one limit.
        // Trust it only there, because anyone can send this header to a server that is reached directly.
        if (configuration["WEBSITE_SITE_NAME"] is { Length: > 0 })
        {
            services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.KnownIPNetworks.Clear();
                options.KnownProxies.Clear();
            });
        }
    }

    private static Task SetStatus(HttpResponse response, int status)
    {
        response.StatusCode = status;
        return Task.CompletedTask;
    }
}
