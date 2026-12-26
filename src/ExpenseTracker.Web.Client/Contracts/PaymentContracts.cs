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
