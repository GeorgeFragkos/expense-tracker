using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Client.Dates;
using ExpenseTracker.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Web.Features.Recurring;

/// <summary>
/// Adds the repeating payments that have come due. The free Azure plan sleeps, so there is no timer.
/// This runs whenever the app is used instead.
/// </summary>
public sealed class RecurringCatchUp(AppDbContext db, OwnerClock ownerClock, TimeProvider time)
{
    private const int DaysToKeepDeleted = 30;

    /// <summary>Adds every payment due up to today, and removes payments that were deleted long ago.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var today = await ownerClock.TodayAsync(cancellationToken);
        var due = db.RecurringPayments.Where(r => r.NextDueDate <= today);
        var deletedBefore = now.AddDays(-DaysToKeepDeleted);
        var expired = db.Payments.Where(p => p.DeletedUtc < deletedBefore);

        // Most of the time there is nothing to do, so do not block other requests.
        if (!await due.AnyAsync(cancellationToken) && !await expired.AnyAsync(cancellationToken))
        {
            return;
        }

        // SQLite allows one writer at a time, so a second run waits here and then finds nothing left to add.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var recurring in await due.ToListAsync(cancellationToken))
        {
            while (recurring.NextDueDate is { } date && date <= today)
            {
                db.Payments.Add(new Payment
                {
                    AmountCents = recurring.AmountCents,
                    Merchant = recurring.Merchant,
                    CategoryId = recurring.CategoryId,
                    Date = date,
                    // The real time is unknown. Noon only decides the place in the list.
                    OccurredUtc = date.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc),
                    PaidWith = recurring.PaidWith,
                    Note = recurring.Note,
                    Source = PaymentSource.Recurring,
                    RecurringPaymentId = recurring.Id,
                    RecurringDueDate = date,
                    CreatedUtc = now
                });
                recurring.NextDueDate = RecurrenceSchedule.NextDue(
                    recurring.StartDate, recurring.Frequency, recurring.EndDate, date.AddDays(1));
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await expired.ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
