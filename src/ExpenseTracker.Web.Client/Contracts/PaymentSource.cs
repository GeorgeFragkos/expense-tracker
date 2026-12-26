namespace ExpenseTracker.Web.Client.Contracts;

/// <summary>How a payment got into the app.</summary>
public enum PaymentSource
{
    /// <summary>Sent by the iPhone shortcut.</summary>
    ApplePay,

    /// <summary>Added by hand.</summary>
    Manual,

    /// <summary>Added by a recurring payment.</summary>
    Recurring
}
