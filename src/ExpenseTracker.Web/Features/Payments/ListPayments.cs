using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Web.Features.Payments;

/// <summary>Lists payments, newest first.</summary>
public static class ListPayments
{
    private const int MaxTake = 100;

    /// <summary>Adds the endpoint.</summary>
    public static void MapListPayments(this IEndpointRouteBuilder api) => api.MapGet("/payments", ListAsync);

    private static async Task<Ok<PaymentPage>> ListAsync(
        AppDbContext db, CancellationToken cancellationToken, int skip = 0, int take = 50)
    {
        var payments = db.Payments.Where(p => p.DeletedUtc == null);
        var total = await payments.CountAsync(cancellationToken);

        // The ID settles the order of payments made at the same moment, so none is skipped between pages.
        var items = await payments
            .OrderByDescending(p => p.OccurredUtc).ThenByDescending(p => p.Id)
            .Skip(Math.Max(skip, 0)).Take(Math.Clamp(take, 1, MaxTake))
            .ToItems(db)
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(new PaymentPage(items, total));
    }

    /// <summary>Reads payments in the form the pages use.</summary>
    internal static IQueryable<PaymentItem> ToItems(this IQueryable<Payment> payments, AppDbContext db) =>
        payments.Select(p => new PaymentItem(
            p.Id, p.AmountCents, p.Merchant, p.CategoryId,
            db.Categories.Where(c => c.Id == p.CategoryId).Select(c => c.Name).Single(),
            p.Date, p.PaidWith, p.Note, p.Source, p.NeedsReview, p.RawText));
}
