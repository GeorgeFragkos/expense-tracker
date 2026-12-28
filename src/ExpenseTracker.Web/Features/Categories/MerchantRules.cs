using ExpenseTracker.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Web.Features.Categories;

/// <summary>Remembers which category belongs to each shop.</summary>
public sealed class MerchantRules(AppDbContext db)
{
    /// <summary>Gives the same text for a shop's name, whatever its case and spacing.</summary>
    public static string Key(string merchant) =>
        string.Join(' ', merchant.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    /// <summary>Finds the category remembered for a shop, or the fallback.</summary>
    public async Task<int> ResolveAsync(string? merchant, CancellationToken cancellationToken = default)
    {
        var key = Key(merchant ?? "");
        var remembered = await db.MerchantRules.Where(r => r.MerchantKey == key)
            .Select(r => (int?)r.CategoryId).SingleOrDefaultAsync(cancellationToken);

        return remembered
            ?? await db.Categories.Where(c => c.IsFallback).Select(c => c.Id).SingleAsync(cancellationToken);
    }

    /// <summary>Uses this category for the shop's future payments. The caller saves the change.</summary>
    public async Task RememberAsync(string merchant, int categoryId, CancellationToken cancellationToken = default)
    {
        var key = Key(merchant);
        if (await db.MerchantRules.FindAsync([key], cancellationToken) is { } rule)
        {
            rule.CategoryId = categoryId;
        }
        else
        {
            db.MerchantRules.Add(new MerchantRule { MerchantKey = key, CategoryId = categoryId });
        }
    }
}
