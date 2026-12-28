using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Web.Features.Categories;

/// <summary>Lists and changes the spending categories.</summary>
public static class CategoryEndpoints
{
    /// <summary>Adds the endpoints.</summary>
    public static void MapCategories(this IEndpointRouteBuilder api)
    {
        var categories = api.MapGroup("/categories");
        categories.MapGet("", ListAsync);
        categories.MapGet("/suggestion", SuggestAsync);
        categories.MapPost("", AddAsync);
        categories.MapPut("/{id:int}", RenameAsync);
        categories.MapDelete("/{id:int}", DeleteAsync);
    }

    private static async Task<Ok<List<CategoryItem>>> ListAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var categories = await db.Categories
            .Select(c => new CategoryItem(c.Id, c.Name, c.IsFallback)).ToListAsync(cancellationToken);

        // Sorted here because SQLite does not sort Greek names correctly.
        return TypedResults.Ok(categories
            .OrderBy(c => c.IsFallback).ThenBy(c => c.Name, StringComparer.InvariantCultureIgnoreCase).ToList());
    }

    private static async Task<Ok<CategoryItem>> SuggestAsync(
        AppDbContext db, MerchantRules rules, CancellationToken cancellationToken, string? merchant = null)
    {
        var id = await rules.ResolveAsync(merchant, cancellationToken);
        return TypedResults.Ok(await db.Categories.Where(c => c.Id == id)
            .Select(c => new CategoryItem(c.Id, c.Name, c.IsFallback)).SingleAsync(cancellationToken));
    }

    private static async Task<Results<Ok<CategoryItem>, ProblemHttpResult>> AddAsync(
        SaveCategory request, AppDbContext db, CancellationToken cancellationToken)
    {
        // SQLite allows one writer at a time, so two equal names cannot be added at the same moment.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var name = request.Name.Trim();
        if (await IsTakenAsync(db, name, exceptId: null, cancellationToken))
        {
            return NameTaken();
        }

        var category = new Category { Name = name };
        db.Categories.Add(category);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.Ok(ToItem(category));
    }

    private static async Task<Results<Ok<CategoryItem>, NotFound, ProblemHttpResult>> RenameAsync(
        int id, SaveCategory request, AppDbContext db, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await db.Categories.FindAsync([id], cancellationToken) is not { } category)
        {
            return TypedResults.NotFound();
        }

        var name = request.Name.Trim();
        if (await IsTakenAsync(db, name, exceptId: id, cancellationToken))
        {
            return NameTaken();
        }

        category.Name = name;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.Ok(ToItem(category));
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> DeleteAsync(
        int id, AppDbContext db, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await db.Categories.FindAsync([id], cancellationToken) is not { } category)
        {
            return TypedResults.NotFound();
        }

        if (category.IsFallback)
        {
            return TypedResults.Problem(
                "This category cannot be deleted, because other payments move to it.", statusCode: StatusCodes.Status409Conflict);
        }

        // Deleted payments move too, because they can still be restored. Remembered shops go with the category.
        var fallbackId = await db.Categories.Where(c => c.IsFallback).Select(c => c.Id).SingleAsync(cancellationToken);
        await db.Payments.Where(p => p.CategoryId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.CategoryId, fallbackId), cancellationToken);
        await db.RecurringPayments.Where(r => r.CategoryId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.CategoryId, fallbackId), cancellationToken);
        db.Categories.Remove(category);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>Compares in memory, because SQLite ignores case only for English letters.</summary>
    private static async Task<bool> IsTakenAsync(
        AppDbContext db, string name, int? exceptId, CancellationToken cancellationToken)
    {
        var names = await db.Categories.Where(c => c.Id != exceptId).Select(c => c.Name).ToListAsync(cancellationToken);
        return names.Contains(name, StringComparer.OrdinalIgnoreCase);
    }

    private static CategoryItem ToItem(Category category) => new(category.Id, category.Name, category.IsFallback);

    private static ProblemHttpResult NameTaken() => TypedResults.Problem(
        "You already have a category with this name.", statusCode: StatusCodes.Status409Conflict);
}
