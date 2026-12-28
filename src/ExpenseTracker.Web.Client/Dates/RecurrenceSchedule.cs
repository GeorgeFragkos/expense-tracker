using ExpenseTracker.Web.Client.Contracts;

namespace ExpenseTracker.Web.Client.Dates;

/// <summary>Works out when a repeating payment is due. The server and the form both use it.</summary>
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
    public static DateOnly? NextDue(DateOnly start, Frequency frequency, DateOnly? end, DateOnly date)
    {
        var due = FirstOnOrAfter(start, frequency, date);
        return due > end ? null : due;
    }

    /// <summary>How many payments are due from the start up to and including a date.</summary>
    public static int CountUpTo(DateOnly start, Frequency frequency, DateOnly? end, DateOnly date)
    {
        var count = 0;
        for (var due = NextDue(start, frequency, end, start);
             due <= date;
             due = NextDue(start, frequency, end, due.Value.AddDays(1)))
        {
            count++;
        }

        return count;
    }
}
