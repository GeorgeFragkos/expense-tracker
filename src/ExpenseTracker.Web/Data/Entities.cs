using ExpenseTracker.Web.Client.Contracts;

namespace ExpenseTracker.Web.Data;

/// <summary>One payment.</summary>
public sealed class Payment
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    /// <summary>Amount in euro cents. Empty when the shortcut sent text that could not be read.</summary>
    public long? AmountCents { get; set; }

    public string? Merchant { get; set; }

    public int CategoryId { get; set; }

    /// <summary>The calendar day where the payment was made.</summary>
    public DateOnly Date { get; set; }

    /// <summary>The exact moment, used for sorting and to recognise repeats.</summary>
    public DateTime OccurredUtc { get; set; }

    public string? PaidWith { get; set; }

    public string? Note { get; set; }

    public PaymentSource Source { get; set; }

    public bool NeedsReview { get; set; }

    /// <summary>What the shortcut sent, kept so nothing is lost when it cannot be read.</summary>
    public string? RawText { get; set; }

    /// <summary>Identifies one shortcut message, so sending it twice saves it once.</summary>
    public string? CaptureFingerprint { get; set; }

    /// <summary>The repeating payment that added this one.</summary>
    public int? RecurringPaymentId { get; init; }

    /// <summary>The day this one was due. It stays the same when the owner changes the date.</summary>
    public DateOnly? RecurringDueDate { get; init; }

    public DateTime CreatedUtc { get; set; }

    /// <summary>Set when deleted. The row stays for a while so the owner can undo.</summary>
    public DateTime? DeletedUtc { get; set; }
}

/// <summary>Two payments that look the same, but that the owner wants to keep.</summary>
public sealed class DuplicateDismissal
{
    public Guid FirstId { get; init; }

    public Guid SecondId { get; init; }
}

/// <summary>A payment that repeats, such as rent.</summary>
public sealed class RecurringPayment
{
    public int Id { get; init; }

    public required string Merchant { get; set; }

    public long AmountCents { get; set; }

    public int CategoryId { get; set; }

    public string? PaidWith { get; set; }

    public string? Note { get; set; }

    public Frequency Frequency { get; set; }

    public DateOnly StartDate { get; set; }

    /// <summary>The last day a payment can be due.</summary>
    public DateOnly? EndDate { get; set; }

    public bool IsPaused { get; set; }

    /// <summary>The next payment to add. Empty when paused, ended or deleted.</summary>
    public DateOnly? NextDueDate { get; set; }

    /// <summary>Set when deleted. The row stays because past payments refer to it.</summary>
    public DateTime? DeletedUtc { get; set; }
}

/// <summary>A spending category.</summary>
public sealed class Category
{
    public int Id { get; init; }

    public required string Name { get; set; }

    /// <summary>The category used when no other fits. There is exactly one, and it cannot be deleted.</summary>
    public bool IsFallback { get; init; }
}

/// <summary>The category remembered for a shop.</summary>
public sealed class MerchantRule
{
    /// <summary>The shop's name in a form that ignores case and extra spaces.</summary>
    public required string MerchantKey { get; init; }

    public int CategoryId { get; set; }
}

/// <summary>The key the iPhone shortcut uses. There is at most one row, so a new key replaces the old one.</summary>
public sealed class CaptureKey
{
    /// <summary>The ID of the only row.</summary>
    public const int OnlyId = 1;

    public int Id { get; init; } = OnlyId;

    /// <summary>A SHA-256 hash. The key itself is never stored.</summary>
    public required string Hash { get; set; }

    public DateTime CreatedUtc { get; set; }

    public DateTime? LastUsedUtc { get; set; }
}

/// <summary>Settings for the whole app. There is only one row.</summary>
public sealed class AppSettings
{
    /// <summary>The ID of the only row.</summary>
    public const int OnlyId = 1;

    public int Id { get; init; } = OnlyId;

    /// <summary>The owner's time zone as an IANA name, such as Europe/Athens.</summary>
    public required string TimeZoneId { get; set; }

    public DateTime? LastBackupUtc { get; set; }
}
