using System.ComponentModel.DataAnnotations;

namespace ExpenseTracker.Web.Client.Contracts;

/// <summary>The owner's settings.</summary>
public sealed record SettingsInfo(string TimeZoneId, DateTime? LastBackupUtc);

/// <summary>Changes the time zone, written as an IANA name such as Europe/Athens.</summary>
public sealed record SaveTimeZone([Required, MaxLength(100)] string TimeZoneId);
