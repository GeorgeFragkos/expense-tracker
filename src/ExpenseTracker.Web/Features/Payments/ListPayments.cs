using System.Globalization;
using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Data;
using ExpenseTracker.Web.Features.Recurring;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Web.Features.Payments;

/// <summary>Lists payments, newest first.</summary>
public static class ListPayments
{
    private const int MaxTake = 100;

    /// <summary>Adds the endpoint.</summary>
    public static void MapListPayments(this IEndpointRouteBuilder api) =>
        api.MapGet("/payments", ListAsync).WithCatchUp();

    private static async Task<Ok<PaymentPage>> ListAsync(
        AppDbContext db, CancellationToken cancellationToken,
        int skip = 0, int take = 50, string? search = null, int? categoryId = null, bool review = false)
    {
        var payments = db.Payments.Where(p =>
            p.DeletedUtc == null && (categoryId == null || p.CategoryId == categoryId) && (!review || p.NeedsReview));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var matches = await FindAsync(payments, search.Trim(), cancellationToken);

            // Sent as one value, because SQLite limits how many separate values a query can have.
            payments = payments.Where(p => EF.Parameter(matches).Contains(p.Id));
        }

        var total = await payments.CountAsync(cancellationToken);

        // The ID settles the order of payments made at the same moment, so none is skipped between pages.
        var items = await payments
            .OrderByDescending(p => p.OccurredUtc).ThenByDescending(p => p.Id)
            .Skip(Math.Max(skip, 0)).Take(Math.Clamp(take, 1, MaxTake))
            .ToItems(db)
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(new PaymentPage(items, total));
    }

    /// <summary>Compares in memory, because SQLite ignores case only for English letters.</summary>
    private static async Task<List<Guid>> FindAsync(
        IQueryable<Payment> payments, string search, CancellationToken cancellationToken)
    {
        // shortcut: reads all names and notes for each search, revisit above 50,000 payments.
        var texts = await payments.Select(p => new { p.Id, p.Merchant, p.Note }).ToListAsync(cancellationToken);
        return [.. texts.Where(t => Matches(t.Merchant) || Matches(t.Note)).Select(t => t.Id)];

        bool Matches(string? text) => text is not null && CultureInfo.InvariantCulture.CompareInfo.IndexOf(
            text, search, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
    }

    /// <summary>Reads payments in the form the pages use.</summary>
    internal static IQueryable<PaymentItem> ToItems(this IQueryable<Payment> payments, AppDbContext db) =>
        payments.Select(p => new PaymentItem(
            p.Id, p.AmountCents, p.Merchant, p.CategoryId,
            db.Categories.Where(c => c.Id == p.CategoryId).Select(c => c.Name).Single(),
            p.Date, p.PaidWith, p.Note, p.Source, p.NeedsReview, p.RawText));
}
