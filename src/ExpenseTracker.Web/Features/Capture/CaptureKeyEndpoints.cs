using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Web.Features.Capture;

/// <summary>Lets the owner create or replace the shortcut key.</summary>
public static class CaptureKeyEndpoints
{
    /// <summary>Adds the endpoints for the shortcut key.</summary>
    public static void MapCaptureKey(this IEndpointRouteBuilder api)
    {
        api.MapGet("/capture-key", GetAsync);
        api.MapPost("/capture-key", ReplaceAsync);
    }

    private static async Task<Ok<CaptureKeyInfo>> GetAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var info = await db.CaptureKeys
            .Select(k => new CaptureKeyInfo(k.CreatedUtc, k.LastUsedUtc))
            .SingleOrDefaultAsync(cancellationToken);
        return TypedResults.Ok(info ?? new CaptureKeyInfo(null, null));
    }

    private static async Task<Ok<NewCaptureKey>> ReplaceAsync(
        AppDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        var key = CaptureKeys.Create();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.CaptureKeys.ExecuteDeleteAsync(cancellationToken);
        db.CaptureKeys.Add(new CaptureKey { Hash = CaptureKeys.Hash(key), CreatedUtc = time.GetUtcNow().UtcDateTime });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return TypedResults.Ok(new NewCaptureKey(key));
    }
}
