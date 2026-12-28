namespace ExpenseTracker.Web.Client.Contracts;

/// <summary>Two payments that may be the same purchase.</summary>
public sealed record DuplicatePair(PaymentItem First, PaymentItem Second);

/// <summary>Two payments the owner wants to keep. The order does not matter.</summary>
public sealed record DismissDuplicate(Guid FirstId, Guid SecondId);
