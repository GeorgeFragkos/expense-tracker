using System.ComponentModel.DataAnnotations;
using ExpenseTracker.Web.Client.Money;

namespace ExpenseTracker.Web.Client.Contracts;

/// <summary>How often a payment repeats. There is no 0, so a missing value is noticed.</summary>
public enum Frequency
{
    Weekly = 1,
    Monthly = 2,
    Yearly = 3
}

/// <summary>A payment that repeats. The next date is empty while it is paused and after it has ended.</summary>
public sealed record RecurringItem(
    int Id,
    string Merchant,
    long AmountCents,
    int CategoryId,
    string CategoryName,
    string? PaidWith,
    string? Note,
    Frequency Frequency,
    DateOnly StartDate,
    DateOnly? EndDate,
    bool IsPaused,
    DateOnly? NextDueDate);

/// <summary>A repeating payment to add or change. Changes apply to future payments only.</summary>
public sealed record SaveRecurring(
    [Required, MaxLength(SavePayment.MaxNameLength)] string Merchant,
    [Range(1d, AmountParser.MaxCents)] long AmountCents,
    int CategoryId,
    [EnumDataType(typeof(Frequency))] Frequency Frequency,
    DateOnly StartDate,
    DateOnly? EndDate = null,
    [MaxLength(SavePayment.MaxNameLength)] string? PaidWith = null,
    [MaxLength(SavePayment.MaxNoteLength)] string? Note = null);
