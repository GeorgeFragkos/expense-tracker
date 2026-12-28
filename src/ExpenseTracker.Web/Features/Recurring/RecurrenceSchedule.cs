using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Data;

namespace ExpenseTracker.Web.Features.Recurring;

/// <summary>Works out when a repeating payment is due.</summary>
public static class RecurrenceSchedule
{
    /// <summary>
    /// The first due date on or after a date. It always counts from the start, because counting from the previous
    /// date would turn the 31st into the 28th for good after one February.
    /// </summary>
    public static DateOnly FirstOnOrAfter(DateOnly start, Frequency frequency, DateOnly date)
    {
        if (date <= start)
        {
            return start;
        }

        var years = date.Year - start.Year;
        var repeats = frequency switch
        {
            Frequency.Weekly => (date.DayNumber - start.DayNumber) / 7,
            Frequency.Monthly => years * 12 + date.Month - start.Month,
            Frequency.Yearly => years,
            _ => throw new ArgumentOutOfRangeException(nameof(frequency))
        };
        var due = Repeat(repeats);
        return due < date ? Repeat(repeats + 1) : due;

        // Short months use their last day.
        DateOnly Repeat(int count) => frequency switch
        {
            Frequency.Weekly => start.AddDays(7 * count),
            Frequency.Monthly => start.AddMonths(count),
            _ => start.AddYears(count)
        };
    }

    /// <summary>The first due date on or after a date, or nothing when the payment has ended by then.</summary>
    public static DateOnly? NextDue(RecurringPayment recurring, DateOnly date)
    {
        var due = FirstOnOrAfter(recurring.StartDate, recurring.Frequency, date);
        return due > recurring.EndDate ? null : due;
    }
}
