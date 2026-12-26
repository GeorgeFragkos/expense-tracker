using System.ComponentModel.DataAnnotations;

namespace ExpenseTracker.Web.Client.Contracts;

/// <summary>Tells the app which screen to show first.</summary>
public sealed record AuthState(bool NeedsSetup, bool SignedIn);

/// <summary>Creates the owner, or replaces a forgotten password when the server allows it.</summary>
public sealed record SetupRequest(
    [Required, MaxLength(200)] string Code,
    [Required, EmailAddress, MaxLength(256)] string Email,
    [Required, MaxLength(128)] string Password,
    [Required, MaxLength(100)] string TimeZoneId);

/// <summary>Signs the owner in.</summary>
public sealed record LoginRequest(
    [Required, MaxLength(256)] string Email,
    [Required, MaxLength(128)] string Password);
