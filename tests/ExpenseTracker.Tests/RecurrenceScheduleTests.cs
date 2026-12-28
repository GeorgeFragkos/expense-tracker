extern alias web;

using ExpenseTracker.Web.Client.Contracts;
using web::ExpenseTracker.Web.Features.Recurring;

namespace ExpenseTracker.Tests;

public sealed class RecurrenceScheduleTests
{
    [Theory]
    // Short months use their last day, and later months go back to the 31st.
    [InlineData("2027-01-31", Frequency.Monthly, "2027-02-01", "2027-02-28")]
    [InlineData("2027-01-31", Frequency.Monthly, "2027-03-01", "2027-03-31")]
    [InlineData("2027-01-31", Frequency.Monthly, "2027-04-01", "2027-04-30")]
    [InlineData("2027-01-31", Frequency.Monthly, "2028-02-01", "2028-02-29")]
    [InlineData("2026-12-15", Frequency.Monthly, "2027-01-16", "2027-02-15")]
    [InlineData("2028-02-29", Frequency.Yearly, "2028-03-01", "2029-02-28")]
    [InlineData("2028-02-29", Frequency.Yearly, "2031-03-01", "2032-02-29")]
    [InlineData("2026-12-28", Frequency.Weekly, "2026-12-29", "2027-01-04")]
    [InlineData("2026-12-28", Frequency.Weekly, "2027-01-05", "2027-01-11")]
    public void Next_date_is_calculated_from_the_start(string start, Frequency frequency, string date, string expected) =>
        Assert.Equal(Day(expected), RecurrenceSchedule.FirstOnOrAfter(Day(start), frequency, Day(date)));

    [Theory]
    [InlineData(Frequency.Weekly)]
    [InlineData(Frequency.Monthly)]
    [InlineData(Frequency.Yearly)]
    public void Start_and_due_dates_are_included(Frequency frequency)
    {
        var start = Day("2026-12-28");

        Assert.Equal(start, RecurrenceSchedule.FirstOnOrAfter(start, frequency, Day("2020-01-01")));
        Assert.Equal(start, RecurrenceSchedule.FirstOnOrAfter(start, frequency, start));
        var second = RecurrenceSchedule.FirstOnOrAfter(start, frequency, start.AddDays(1));
        Assert.True(second > start);
        Assert.Equal(second, RecurrenceSchedule.FirstOnOrAfter(start, frequency, second));
    }

    private static DateOnly Day(string text) => DateOnly.Parse(text);
}
