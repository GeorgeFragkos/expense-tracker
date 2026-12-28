using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Data;
using ExpenseTracker.Web.Features.Categories;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Web.Features.Payments;

/// <summary>Adds, changes, deletes and restores payments.</summary>
public static class EditPayments
{
    private static readonly DateOnly FirstDate = new(2000, 1, 1), LastDate = new(2099, 12, 31);

    /// <summary>Adds the endpoints.</summary>
    public static void MapEditPayments(this IEndpointRouteBuilder api)
    {
        var payments = api.MapGroup("/payments");
        payments.MapGet("/{id:guid}", GetAsync);
        payments.MapPost("", AddAsync);
        payments.MapPut("/{id:guid}", ChangeAsync);
        payments.MapDelete("/{id:guid}", DeleteAsync);
        payments.MapPost("/{id:guid}/restore", RestoreAsync);
    }

    private static async Task<Results<Ok<PaymentItem>, ProblemHttpResult>> GetAsync(
        Guid id, AppDbContext db, CancellationToken cancellationToken) =>
        await Existing(db, id).ToItems(db).SingleOrDefaultAsync(cancellationToken) is { } payment
            ? TypedResults.Ok(payment)
            : NotFound();

    private static async Task<Results<Ok<PaymentItem>, ProblemHttpResult>> AddAsync(
        SavePayment request, AppDbContext db, MerchantRules rules, OwnerClock ownerClock, TimeProvider time,
        CancellationToken cancellationToken)
    {
        if (await FindProblemAsync(request, db, cancellationToken) is { } problem)
        {
            return problem;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var payment = new Payment
        {
            CategoryId = await rules.ResolveAsync(request.Merchant, cancellationToken),
            Date = await ownerClock.TodayAsync(cancellationToken),
            OccurredUtc = now,
            Source = PaymentSource.Manual,
            CreatedUtc = now
        };
        db.Payments.Add(payment);
        await ApplyAsync(payment, request, rules, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(await Existing(db, payment.Id).ToItems(db).SingleAsync(cancellationToken));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ChangeAsync(
        Guid id, SavePayment request, AppDbContext db, MerchantRules rules, CancellationToken cancellationToken)
    {
        if (await Existing(db, id).SingleOrDefaultAsync(cancellationToken) is not { } payment)
        {
            return NotFound();
        }

        if (await FindProblemAsync(request, db, cancellationToken) is { } problem)
        {
            return problem;
        }

        await ApplyAsync(payment, request, rules, cancellationToken);
        payment.NeedsReview = false;
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid id, AppDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var deleted = await Existing(db, id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.DeletedUtc, now), cancellationToken);
        return deleted == 0 ? NotFound() : TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RestoreAsync(
        Guid id, AppDbContext db, CancellationToken cancellationToken)
    {
        var restored = await db.Payments.Where(p => p.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.DeletedUtc, (DateTime?)null), cancellationToken);
        return restored == 0 ? NotFound() : TypedResults.NoContent();
    }

    /// <summary>Checks what the limits on the request itself cannot.</summary>
    private static async Task<ProblemHttpResult?> FindProblemAsync(
        SavePayment request, AppDbContext db, CancellationToken cancellationToken)
    {
        if (request.Date is { } date && (date < FirstDate || date > LastDate))
        {
            return Problem("Choose a date between 2000 and 2099.", StatusCodes.Status400BadRequest);
        }

        return request.CategoryId is { } id && !await db.Categories.AnyAsync(c => c.Id == id, cancellationToken)
            ? Problem("This category no longer exists. Choose another one.", StatusCodes.Status400BadRequest)
            : null;
    }

    private static async Task ApplyAsync(
        Payment payment, SavePayment request, MerchantRules rules, CancellationToken cancellationToken)
    {
        payment.AmountCents = request.AmountCents;
        payment.Merchant = Clean(request.Merchant);
        payment.PaidWith = Clean(request.PaidWith);
        payment.Note = Clean(request.Note);

        if (request.Date is { } date)
        {
            // Lists are sorted by the exact moment, so it moves by the same number of days.
            payment.OccurredUtc = payment.OccurredUtc.AddDays(date.DayNumber - payment.Date.DayNumber);
            payment.Date = date;
        }

        if (request.CategoryId is { } categoryId)
        {
            payment.CategoryId = categoryId;
            if (payment.Merchant is { } merchant)
            {
                await rules.RememberAsync(merchant, categoryId, cancellationToken);
            }
        }
    }

    private static IQueryable<Payment> Existing(AppDbContext db, Guid id) =>
        db.Payments.Where(p => p.Id == id && p.DeletedUtc == null);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static ProblemHttpResult NotFound() => Problem("This payment no longer exists.", StatusCodes.Status404NotFound);

    private static ProblemHttpResult Problem(string detail, int status) => TypedResults.Problem(detail, statusCode: status);
}
