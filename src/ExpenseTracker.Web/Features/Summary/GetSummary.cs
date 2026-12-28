using System.Globalization;
using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Data;
using ExpenseTracker.Web.Features.Duplicates;
using ExpenseTracker.Web.Features.Export;
using ExpenseTracker.Web.Features.Payments;
using ExpenseTracker.Web.Features.Recurring;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Web.Features.Summary;

/// <summary>Adds up one month for the home screen.</summary>
public static class GetSummary
{
    private const string MonthFormat = "yyyy-MM";
    private const int LatestCount = 10;

    /// <summary>Adds the endpoint.</summary>
    public static void MapSummary(this IEndpointRouteBuilder api) =>
        api.MapGet("/summary", SummariseAsync).WithCatchUp();

    private static async Task<Results<Ok<MonthSummary>, ProblemHttpResult>> SummariseAsync(
        AppDbContext db, OwnerClock ownerClock, TimeProvider time, CancellationToken cancellationToken, string? month = null)
    {
        DateOnly day;
        if (month is null)
        {
            day = await ownerClock.TodayAsync(cancellationToken);
        }
        else if (!DateOnly.TryParseExact(month, MonthFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
        {
            return TypedResults.Problem("Write the month as 2026-12.", statusCode: StatusCodes.Status400BadRequest);
        }

        var first = new DateOnly(day.Year, day.Month, 1);
        var last = new DateOnly(day.Year, day.Month, DateTime.DaysInMonth(day.Year, day.Month));
        var existing = db.Payments.Where(p => p.DeletedUtc == null);
        var inMonth = existing.Where(p => p.Date >= first && p.Date <= last);

        var totals = await inMonth.Where(p => p.AmountCents != null)
            .GroupBy(p => p.CategoryId)
            .Select(g => new { CategoryId = g.Key, Cents = g.Sum(p => p.AmountCents!.Value) })
            .ToListAsync(cancellationToken);
        var names = await db.Categories.ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var latest = await inMonth
            .OrderByDescending(p => p.OccurredUtc).ThenByDescending(p => p.Id)
            .Take(LatestCount).ToItems(db).ToListAsync(cancellationToken);

        return TypedResults.Ok(new MonthSummary(
            first.ToString(MonthFormat, CultureInfo.InvariantCulture),
            totals.Sum(t => t.Cents),
            [.. totals.Select(t => new CategoryTotal(t.CategoryId, names[t.CategoryId], t.Cents))
                .OrderByDescending(t => t.TotalCents).ThenBy(t => t.CategoryId)],
            latest,
            await existing.CountAsync(p => p.NeedsReview, cancellationToken),
            await db.PossibleDuplicates().CountAsync(cancellationToken),
            await IsBackupDueAsync(db, existing, time.GetUtcNow().UtcDateTime, cancellationToken)));
    }

    /// <summary>Counts from the last full copy, or from when the first payment was added.</summary>
    private static async Task<bool> IsBackupDueAsync(
        AppDbContext db, IQueryable<Payment> existing, DateTime now, CancellationToken cancellationToken)
    {
        var firstAdded = await existing.MinAsync(p => (DateTime?)p.CreatedUtc, cancellationToken);
        var lastBackup = await db.Settings.Select(s => s.LastBackupUtc).SingleAsync(cancellationToken);
        return firstAdded is not null && now - (lastBackup ?? firstAdded) > ExportEndpoints.BackupInterval;
    }
}
