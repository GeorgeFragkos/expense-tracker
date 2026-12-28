using System.ComponentModel.DataAnnotations;

namespace ExpenseTracker.Web.Client.Contracts;

/// <summary>A spending category. The fallback is used when no other fits, and cannot be deleted.</summary>
public sealed record CategoryItem(int Id, string Name, bool IsFallback);

/// <summary>The name of a new or renamed category.</summary>
public sealed record SaveCategory([Required, MaxLength(SaveCategory.MaxNameLength)] string Name)
{
    /// <summary>The longest name that is accepted.</summary>
    public const int MaxNameLength = 50;
}
