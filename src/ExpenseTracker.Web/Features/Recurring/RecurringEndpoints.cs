using System.Linq.Expressions;
using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Client.Dates;
using ExpenseTracker.Web.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Web.Features.Recurring;

/// <summary>Lists, adds, changes, pauses and deletes repeating payments.</summary>
public static class RecurringEndpoints
{
    private static readonly DateOnly LastDate = new(2099, 12, 31);

    /// <summary>
    /// Adds the endpoints. Payments that are already due are added first, so a change affects only future ones.
    /// </summary>
    public static void MapRecurring(this IEndpointRouteBuilder api)
    {
        var recurring = api.MapGroup("/recurring").WithCatchUp();
        recurring.MapGet("", ListAsync);
        recurring.MapPost("", AddAsync);
        recurring.MapPut("/{id:int}", ChangeAsync);
        recurring.MapDelete("/{id:int}", DeleteAsync);
        recurring.MapPost("/{id:int}/pause", PauseAsync);
        recurring.MapPost("/{id:int}/resume", ResumeAsync);
    }

    /// <summary>Adds the payments that are due before the request runs.</summary>
    public static TBuilder WithCatchUp<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            await http.RequestServices.GetRequiredService<RecurringCatchUp>().RunAsync(http.RequestAborted);
            return await next(context);
        });

    private static async Task<Ok<List<RecurringItem>>> ListAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var items = await Existing(db).Select(ToItem(db)).ToListAsync(cancellationToken);

        // The next one due comes first. Paused and ended ones come last.
        return TypedResults.Ok(items
            .OrderBy(r => r.NextDueDate ?? DateOnly.MaxValue)
            .ThenBy(r => r.Merchant, StringComparer.InvariantCultureIgnoreCase).ToList());
    }

    private static async Task<Results<Ok<RecurringItem>, ProblemHttpResult>> AddAsync(
        SaveRecurring request, AppDbContext db, OwnerClock ownerClock, RecurringCatchUp catchUp,
        CancellationToken cancellationToken)
    {
        var today = await ownerClock.TodayAsync(cancellationToken);
        if (await FindProblemAsync(request, currentStart: null, today, db, cancellationToken) is { } problem)
        {
            return problem;
        }

        var recurring = new RecurringPayment { Merchant = request.Merchant };
        Apply(recurring, request);
        recurring.NextDueDate = RecurrenceSchedule.NextDue(
            recurring.StartDate, recurring.Frequency, recurring.EndDate, recurring.StartDate);
        db.RecurringPayments.Add(recurring);
        await db.SaveChangesAsync(cancellationToken);

        // The start can be in the past.
        await catchUp.RunAsync(cancellationToken);
        return TypedResults.Ok(await db.RecurringPayments.Where(r => r.Id == recurring.Id)
            .Select(ToItem(db)).SingleAsync(cancellationToken));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ChangeAsync(
        int id, SaveRecurring request, AppDbContext db, OwnerClock ownerClock, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await FindAsync(db, id, cancellationToken) is not { } recurring)
        {
            return NotFound();
        }

        var today = await ownerClock.TodayAsync(cancellationToken);
        if (await FindProblemAsync(request, recurring.StartDate, today, db, cancellationToken) is { } problem)
        {
            return problem;
        }

        Apply(recurring, request);
        if (!recurring.IsPaused)
        {
            recurring.NextDueDate = await NextNewDateAsync(recurring, today, db, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        int id, AppDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var deleted = await Existing(db).Where(r => r.Id == id).ExecuteUpdateAsync(
            s => s.SetProperty(r => r.DeletedUtc, now).SetProperty(r => r.NextDueDate, (DateOnly?)null), cancellationToken);
        return deleted == 0 ? NotFound() : TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> PauseAsync(
        int id, AppDbContext db, CancellationToken cancellationToken)
    {
        var paused = await Existing(db).Where(r => r.Id == id).ExecuteUpdateAsync(
            s => s.SetProperty(r => r.IsPaused, true).SetProperty(r => r.NextDueDate, (DateOnly?)null), cancellationToken);
        return paused == 0 ? NotFound() : TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ResumeAsync(
        int id, AppDbContext db, OwnerClock ownerClock, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await FindAsync(db, id, cancellationToken) is not { } recurring)
        {
            return NotFound();
        }

        recurring.IsPaused = false;
        recurring.NextDueDate = await NextNewDateAsync(
            recurring, await ownerClock.TodayAsync(cancellationToken), db, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>The first due date from today that has not been added yet.</summary>
    private static async Task<DateOnly?> NextNewDateAsync(
        RecurringPayment recurring, DateOnly today, AppDbContext db, CancellationToken cancellationToken)
    {
        var lastAdded = await db.Payments.Where(p => p.RecurringPaymentId == recurring.Id)
            .MaxAsync(p => p.RecurringDueDate, cancellationToken);
        return RecurrenceSchedule.NextDue(
            recurring.StartDate, recurring.Frequency, recurring.EndDate,
            lastAdded >= today ? lastAdded.Value.AddDays(1) : today);
    }

    /// <summary>Checks what the limits on the request itself cannot.</summary>
    private static async Task<ProblemHttpResult?> FindProblemAsync(
        SaveRecurring request, DateOnly? currentStart, DateOnly today, AppDbContext db, CancellationToken cancellationToken)
    {
        // An old start date can stay, but a new one must not add years of payments at once.
        if (request.StartDate != currentStart && (request.StartDate < today.AddYears(-1) || request.StartDate > LastDate))
        {
            return Problem("Choose a start date from the last year or later.");
        }

        if (request.EndDate < request.StartDate)
        {
            return Problem("The end date must not be before the start date.");
        }

        if (request.EndDate > LastDate)
        {
            return Problem("Choose an end date before 2100.");
        }

        return await db.Categories.AnyAsync(c => c.Id == request.CategoryId, cancellationToken)
            ? null
            : Problem("This category no longer exists. Choose another one.");
    }

    private static void Apply(RecurringPayment recurring, SaveRecurring request)
    {
        recurring.Merchant = request.Merchant.Trim();
        recurring.AmountCents = request.AmountCents;
        recurring.CategoryId = request.CategoryId;
        recurring.PaidWith = Clean(request.PaidWith);
        recurring.Note = Clean(request.Note);
        recurring.Frequency = request.Frequency;
        recurring.StartDate = request.StartDate;
        recurring.EndDate = request.EndDate;
    }

    private static Expression<Func<RecurringPayment, RecurringItem>> ToItem(AppDbContext db) => r => new RecurringItem(
        r.Id, r.Merchant, r.AmountCents, r.CategoryId,
        db.Categories.Where(c => c.Id == r.CategoryId).Select(c => c.Name).Single(),
        r.PaidWith, r.Note, r.Frequency, r.StartDate, r.EndDate, r.IsPaused, r.NextDueDate);

    private static IQueryable<RecurringPayment> Existing(AppDbContext db) =>
        db.RecurringPayments.Where(r => r.DeletedUtc == null);

    /// <summary>Reads the row again, because catch-up in the same request may have loaded an older version.</summary>
    private static async Task<RecurringPayment?> FindAsync(AppDbContext db, int id, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        return await Existing(db).SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static ProblemHttpResult NotFound() => TypedResults.Problem(
        "This recurring payment no longer exists.", statusCode: StatusCodes.Status404NotFound);

    private static ProblemHttpResult Problem(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status400BadRequest);
}
