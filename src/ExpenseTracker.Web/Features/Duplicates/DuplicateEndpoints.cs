using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Data;
using ExpenseTracker.Web.Features.Payments;
using ExpenseTracker.Web.Features.Recurring;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Web.Features.Duplicates;

/// <summary>Finds payments that may have been saved twice. Only the owner decides what to delete.</summary>
public static class DuplicateEndpoints
{
    /// <summary>Adds the endpoints.</summary>
    public static void MapDuplicates(this IEndpointRouteBuilder api)
    {
        var duplicates = api.MapGroup("/duplicates");
        duplicates.MapGet("", ListAsync).WithCatchUp();
        duplicates.MapPost("/dismiss", DismissAsync);
    }

    /// <summary>
    /// Payments with the same amount, at most a day apart, that were added in different ways. Two equal payments
    /// from the same source are normal, such as two bus tickets.
    /// </summary>
    internal static IQueryable<PossibleDuplicate> PossibleDuplicates(this AppDbContext db)
    {
        var payments = db.Payments.Where(p => p.DeletedUtc == null && p.AmountCents != null);
        return
            from first in payments
            from second in payments
            where first.AmountCents == second.AmountCents
                && first.Date <= second.Date.AddDays(1) && second.Date <= first.Date.AddDays(1)
                // The fixed order of the sources makes each pair appear once.
                && ((first.Source == PaymentSource.ApplePay && second.Source != PaymentSource.ApplePay)
                    || (first.Source == PaymentSource.Manual && second.Source == PaymentSource.Recurring))
                && !db.DuplicateDismissals.Any(d =>
                    (d.FirstId == first.Id && d.SecondId == second.Id) || (d.FirstId == second.Id && d.SecondId == first.Id))
            orderby first.OccurredUtc descending, first.Id, second.Id
            select new PossibleDuplicate(first.Id, second.Id);
    }

    private static async Task<Ok<List<DuplicatePair>>> ListAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var pairs = await db.PossibleDuplicates().ToListAsync(cancellationToken);
        var ids = pairs.SelectMany(p => new[] { p.FirstId, p.SecondId }).Distinct().ToList();

        // Sent as one value, because SQLite limits how many separate values a query can have.
        var payments = await db.Payments.Where(p => EF.Parameter(ids).Contains(p.Id))
            .ToItems(db).ToDictionaryAsync(p => p.Id, cancellationToken);
        return TypedResults.Ok(pairs.Select(p => new DuplicatePair(payments[p.FirstId], payments[p.SecondId])).ToList());
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DismissAsync(
        DismissDuplicate request, AppDbContext db, CancellationToken cancellationToken)
    {
        // SQLite allows one writer at a time, so pressing the button twice cannot add the pair twice.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await db.Payments.CountAsync(p => p.Id == request.FirstId || p.Id == request.SecondId, cancellationToken) != 2)
        {
            return TypedResults.Problem("This payment no longer exists.", statusCode: StatusCodes.Status404NotFound);
        }

        if (await db.DuplicateDismissals.FindAsync([request.FirstId, request.SecondId], cancellationToken) is null)
        {
            db.DuplicateDismissals.Add(new DuplicateDismissal { FirstId = request.FirstId, SecondId = request.SecondId });
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>The IDs of two payments that may be the same purchase.</summary>
    internal sealed record PossibleDuplicate(Guid FirstId, Guid SecondId);
}
