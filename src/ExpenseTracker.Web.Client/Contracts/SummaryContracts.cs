namespace ExpenseTracker.Web.Client.Contracts;

/// <summary>What was spent in one month, written as "2026-12". The last three values cover all months.</summary>
public sealed record MonthSummary(
    string Month,
    long TotalCents,
    IReadOnlyList<CategoryTotal> Categories,
    IReadOnlyList<PaymentItem> Latest,
    int NeedsReviewCount,
    int DuplicateCount,
    bool BackupDue);

/// <summary>What was spent on one category.</summary>
public sealed record CategoryTotal(int CategoryId, string Name, long TotalCents);
