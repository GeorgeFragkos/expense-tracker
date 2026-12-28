using System.Globalization;
using System.Text;
using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Client.Layout;
using ExpenseTracker.Web.Data;
using ExpenseTracker.Web.Features.Payments;
using ExpenseTracker.Web.Features.Recurring;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Web.Features.Export;

/// <summary>Lets the owner download their data.</summary>
public static class ExportEndpoints
{
    /// <summary>How long a full copy is recent enough.</summary>
    public static readonly TimeSpan BackupInterval = TimeSpan.FromDays(30);

    // Amounts use a decimal comma, and spreadsheets in those countries expect semicolons between columns.
    private const char Separator = ';';

    /// <summary>Adds the endpoints.</summary>
    public static void MapExport(this IEndpointRouteBuilder api)
    {
        var export = api.MapGroup("/export").AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
        export.MapGet("/csv", GetCsvAsync).WithCatchUp();
        export.MapGet("/database", GetDatabaseAsync);
        export.MapPost("/database/saved", ConfirmAsync);
    }

    private static async Task<FileContentHttpResult> GetCsvAsync(
        AppDbContext db, OwnerClock ownerClock, CancellationToken cancellationToken)
    {
        var payments = await db.Payments.Where(p => p.DeletedUtc == null)
            .OrderByDescending(p => p.OccurredUtc).ThenByDescending(p => p.Id)
            .ToItems(db).ToListAsync(cancellationToken);

        var csv = new StringBuilder();
        AddRow("Date", "Merchant", "Amount", "Category", "Paid with", "Source", "Note");
        foreach (var payment in payments)
        {
            AddRow(
                payment.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), payment.Merchant, Amount(payment),
                payment.CategoryName, payment.PaidWith, PaymentRow.SourceName(payment.Source), payment.Note);
        }

        // Excel needs the mark at the start to read Greek letters.
        byte[] content = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];
        var today = await ownerClock.TodayAsync(cancellationToken);
        return TypedResults.File(content, "text/csv", $"expenses-{today:yyyy-MM-dd}.csv");

        void AddRow(params string?[] fields) => csv.AppendJoin(Separator, fields.Select(Escape)).Append("\r\n");
    }

    private static string Amount(PaymentItem payment) => payment.AmountCents is { } cents
        ? string.Create(CultureInfo.InvariantCulture, $"{cents / 100},{cents % 100:00}")
        : "";

    /// <summary>Keeps text in one cell, and stops a spreadsheet from running it as a formula.</summary>
    private static string Escape(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        if (text[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            text = "'" + text;
        }

        return text.AsSpan().IndexOfAny([Separator, '"', '\r', '\n']) < 0 ? text : $"\"{text.Replace("\"", "\"\"")}\"";
    }

    private static async Task<FileStreamHttpResult> GetDatabaseAsync(
        StoragePaths paths, OwnerClock ownerClock, CancellationToken cancellationToken)
    {
        var today = await ownerClock.TodayAsync(cancellationToken);
        var copy = Path.GetTempFileName();
        try
        {
            DatabaseStartup.Copy(paths.DatabaseFile, copy);

            // The copy deletes itself after it is sent.
            var stream = new FileStream(
                copy, FileMode.Open, FileAccess.Read, FileShare.None, bufferSize: 81920,
                FileOptions.Asynchronous | FileOptions.DeleteOnClose);
            return TypedResults.Stream(stream, "application/octet-stream", $"expense-tracker-backup-{today:yyyy-MM-dd}.db");
        }
        catch
        {
            File.Delete(copy);
            throw;
        }
    }

    /// <summary>The browser calls this after saving, because a cancelled download is not a backup.</summary>
    private static async Task<NoContent> ConfirmAsync(AppDbContext db, TimeProvider time, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        await db.Settings.ExecuteUpdateAsync(s => s.SetProperty(x => x.LastBackupUtc, now), cancellationToken);
        return TypedResults.NoContent();
    }
}
