using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Client.Money;
using ExpenseTracker.Web.Data;
using ExpenseTracker.Web.Features.Auth;
using ExpenseTracker.Web.Features.Categories;
using ExpenseTracker.Web.Features.Recurring;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Web.Features.Capture;

/// <summary>Receives payments from the iPhone shortcut.</summary>
public static partial class CaptureEndpoint
{
    private const int MaxBodyBytes = 16 * 1024;
    private const int MaxNameLength = 200;
    private const int MaxRawLength = 2000;

    // The offset is required. Without it the exact moment is unknown.
    private static readonly string[] TimeFormats = ["yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz"];

    /// <summary>Adds the endpoint. It checks its own key, because the shortcut cannot log in.</summary>
    public static void MapCapture(this IEndpointRouteBuilder api) =>
        api.MapPost("/capture", CaptureAsync)
            .AllowAnonymous()
            .RequireRateLimiting(AuthSetup.CaptureLimit)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));

    private static async Task<Results<Ok<CaptureResponse>, UnauthorizedHttpResult>> CaptureAsync(
        CaptureRequest request,
        [FromHeader(Name = "X-Capture-Key")] string? key,
        AppDbContext db,
        OwnerClock ownerClock,
        MerchantRules rules,
        RecurringCatchUp catchUp,
        TimeProvider time,
        ILogger<Payment> logger)
    {
        // Never cancel. If the phone stops waiting, the payment must still be saved.
        var cancellationToken = CancellationToken.None;

        var savedKey = await db.CaptureKeys.SingleOrDefaultAsync(cancellationToken);
        if (key is null || savedKey is null || !CaptureKeys.Matches(key, savedKey.Hash))
        {
            return TypedResults.Unauthorized();
        }

        var now = time.GetUtcNow().UtcDateTime;
        var amountText = AmountText(request.Amount);
        var amountIsRead = TryReadCents(request.Amount, out var cents);
        var timeIsRead = DateTimeOffset.TryParseExact(
            request.OccurredAt, TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var occurredAt);
        var timeIsUnclear = !timeIsRead && !string.IsNullOrWhiteSpace(request.OccurredAt);
        var needsReview = !amountIsRead || cents == 0 || string.IsNullOrWhiteSpace(request.Merchant) || timeIsUnclear;

        // SQLite allows one writer at a time, so a repeat waits here and then finds the first one.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        savedKey.LastUsedUtc = now;

        // Without a time, a repeat cannot be told apart from a second purchase, so both are kept.
        var fingerprint = timeIsRead ? Fingerprint(occurredAt, request.Merchant, amountText) : null;
        var isRepeat = fingerprint is not null
            && await db.Payments.AnyAsync(p => p.CaptureFingerprint == fingerprint, cancellationToken);

        if (!isRepeat)
        {
            var payment = new Payment
            {
                AmountCents = amountIsRead ? cents : null,
                Merchant = Clean(request.Merchant),
                CategoryId = await rules.ResolveAsync(request.Merchant, cancellationToken),
                Date = timeIsRead ? DateOnly.FromDateTime(occurredAt.DateTime) : await ownerClock.TodayAsync(cancellationToken),
                OccurredUtc = timeIsRead ? occurredAt.UtcDateTime : now,
                PaidWith = Clean(request.Card),
                Source = PaymentSource.ApplePay,
                NeedsReview = needsReview,
                RawText = needsReview ? RawText(request, amountText) : null,
                CaptureFingerprint = fingerprint,
                CreatedUtc = now
            };
            db.Payments.Add(payment);
            LogSaved(logger, payment.Id, needsReview);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        try
        {
            await catchUp.RunAsync(cancellationToken);
        }
        catch (Exception error)
        {
            // The payment is saved, so the phone must not get an error. The next visit tries again.
            LogCatchUpFailed(logger, error);
        }

        return TypedResults.Ok(new CaptureResponse(isRepeat ? "already-saved" : "saved"));
    }

    /// <summary>
    /// Reads the amount. In a JSON number the dot is always a decimal point, so 12.345 must not be read
    /// as thousands, the way the text "12.345" is.
    /// </summary>
    private static bool TryReadCents(JsonElement? amount, out long cents)
    {
        cents = 0;
        if (amount is not { ValueKind: JsonValueKind.Number } number)
        {
            return amount is { ValueKind: JsonValueKind.String } text && AmountParser.TryParseCents(text.GetString(), out cents);
        }

        return number.TryGetDecimal(out var value)
            && value == decimal.Round(value, 2)
            && AmountParser.TryParseCents(value.ToString("0.00", CultureInfo.InvariantCulture), out cents);
    }

    private static string? AmountText(JsonElement? amount) =>
        amount is { ValueKind: JsonValueKind.String } text ? text.GetString() : amount?.GetRawText();

    private static string Fingerprint(DateTimeOffset occurredAt, string? merchant, string? amount) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new[] { occurredAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture), merchant, amount })));

    private static string RawText(CaptureRequest request, string? amount) => Cut(
        $"Amount: {amount}\nTime: {request.OccurredAt}\nCard: {request.Card}\nMerchant: {request.Merchant}", MaxRawLength);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : Cut(text.Trim(), MaxNameLength);

    private static string Cut(string text, int length) => text.Length <= length ? text : text[..length];

    // Never log the shop, amount or card.
    [LoggerMessage(Level = LogLevel.Information, Message = "Saved payment {PaymentId}. Needs review: {NeedsReview}")]
    private static partial void LogSaved(ILogger logger, Guid paymentId, bool needsReview);

    [LoggerMessage(Level = LogLevel.Error, Message = "Recurring payments could not be added")]
    private static partial void LogCatchUpFailed(ILogger logger, Exception error);
}
