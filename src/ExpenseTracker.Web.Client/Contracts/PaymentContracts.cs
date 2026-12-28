using System.ComponentModel.DataAnnotations;
using ExpenseTracker.Web.Client.Money;

namespace ExpenseTracker.Web.Client.Contracts;

/// <summary>One payment, as shown in the list.</summary>
public sealed record PaymentItem(
    Guid Id,
    long? AmountCents,
    string? Merchant,
    int CategoryId,
    string CategoryName,
    DateOnly Date,
    string? PaidWith,
    string? Note,
    PaymentSource Source,
    bool NeedsReview,
    string? RawText);

/// <summary>Part of the payment list, and how many payments there are in total.</summary>
public sealed record PaymentPage(IReadOnlyList<PaymentItem> Items, int Total);

/// <summary>
/// A payment added or changed by hand. Without a category, a new payment gets the one remembered for the shop
/// and a changed payment keeps its own. Without a date, a new payment is from today.
/// </summary>
public sealed record SavePayment(
    // Decimal limits, because whole-number limits cannot check very large amounts.
    [Range(1d, AmountParser.MaxCents)] long AmountCents,
    [MaxLength(SavePayment.MaxNameLength)] string? Merchant = null,
    int? CategoryId = null,
    DateOnly? Date = null,
    [MaxLength(SavePayment.MaxNameLength)] string? PaidWith = null,
    [MaxLength(SavePayment.MaxNoteLength)] string? Note = null)
{
    /// <summary>The longest shop or card name that is accepted.</summary>
    public const int MaxNameLength = 200;

    /// <summary>The longest note that is accepted.</summary>
    public const int MaxNoteLength = 1000;
}
