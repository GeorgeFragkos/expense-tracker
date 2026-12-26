using System.Text.Json;

namespace ExpenseTracker.Web.Client.Contracts;

/// <summary>
/// One payment from the iPhone shortcut. Everything is optional, because a payment with missing details
/// is still worth keeping. The amount can be text or a number, depending on how the shortcut is built.
/// </summary>
public sealed record CaptureRequest(string? Merchant, JsonElement? Amount, string? Card, string? OccurredAt);

/// <summary>Tells the shortcut what happened: "saved" or "already-saved".</summary>
public sealed record CaptureResponse(string Status);

/// <summary>A new shortcut key. This is the only time it is shown.</summary>
public sealed record NewCaptureKey(string Key);

/// <summary>When the shortcut key was created and last used. Both are empty when there is no key.</summary>
public sealed record CaptureKeyInfo(DateTime? CreatedUtc, DateTime? LastUsedUtc);
