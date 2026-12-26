using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Web.Data;

/// <summary>Tells the date where the owner lives, because the server runs on UTC.</summary>
public sealed class OwnerClock(AppDbContext db, TimeProvider time)
{
    /// <summary>Today's date in the owner's time zone.</summary>
    public async Task<DateOnly> TodayAsync(CancellationToken cancellationToken = default)
    {
        var zoneId = await db.Settings.Select(s => s.TimeZoneId).SingleAsync(cancellationToken);
        var now = TimeZoneInfo.ConvertTime(time.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(zoneId));
        return DateOnly.FromDateTime(now.DateTime);
    }
}
