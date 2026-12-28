using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Web.Features.Settings;

/// <summary>Shows and changes the owner's settings.</summary>
public static class SettingsEndpoints
{
    /// <summary>Adds the endpoints.</summary>
    public static void MapSettings(this IEndpointRouteBuilder api)
    {
        var settings = api.MapGroup("/settings");
        settings.MapGet("", GetAsync);
        settings.MapPut("/time-zone", SaveTimeZoneAsync);
    }

    private static async Task<Ok<SettingsInfo>> GetAsync(AppDbContext db, CancellationToken cancellationToken) =>
        TypedResults.Ok(await db.Settings.Select(s => new SettingsInfo(s.TimeZoneId, s.LastBackupUtc)).SingleAsync(cancellationToken));

    private static async Task<Results<NoContent, ProblemHttpResult>> SaveTimeZoneAsync(
        SaveTimeZone request, AppDbContext db, CancellationToken cancellationToken)
    {
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(request.TimeZoneId, out _))
        {
            return TypedResults.Problem("Your time zone was not recognised.", statusCode: StatusCodes.Status400BadRequest);
        }

        await db.Settings.ExecuteUpdateAsync(s => s.SetProperty(x => x.TimeZoneId, request.TimeZoneId), cancellationToken);
        return TypedResults.NoContent();
    }
}
