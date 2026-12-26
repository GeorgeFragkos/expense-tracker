extern alias web;

using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using ExpenseTracker.Web.Client.Contracts;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using web::ExpenseTracker.Web.Data;

namespace ExpenseTracker.Tests;

public sealed class CaptureTests : IAsyncLifetime
{
    private const string Time = "2026-12-26T12:00:00+02:00";

    private readonly AppFactory _app = new();
    private HttpClient _owner = null!;
    private HttpClient _phone = null!;

    public async ValueTask InitializeAsync()
    {
        _owner = await _app.CreateOwnerClientAsync();
        _phone = PhoneWith(await CreateKeyAsync());
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task Valid_capture_is_saved()
    {
        Assert.Equal("saved", await CaptureAsync("Test Bakery", "€12.50"));

        var payment = await SinglePaymentAsync();
        Assert.Equal(1250, payment.AmountCents);
        Assert.Equal("Test Bakery", payment.Merchant);
        Assert.Equal("Test Card", payment.PaidWith);
        Assert.Equal(PaymentSource.ApplePay, payment.Source);
        Assert.Equal(new DateOnly(2026, 12, 26), payment.Date);
        Assert.Equal(new DateTime(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc), payment.OccurredUtc);
        Assert.Equal(9, payment.CategoryId);
        Assert.False(payment.NeedsReview);
        Assert.Null(payment.RawText);
    }

    [Theory]
    [InlineData("\"5,00\u00A0€\"", 500)]
    [InlineData("12.5", 1250)]
    [InlineData("7", 700)]
    public async Task Amount_can_be_text_or_a_number(string json, long expected)
    {
        await CaptureJsonAsync($$"""{"merchant":"Test Bakery","amount":{{json}},"occurredAt":"{{Time}}"}""");

        var payment = await SinglePaymentAsync();
        Assert.Equal(expected, payment.AmountCents);
        Assert.False(payment.NeedsReview);
    }

    [Theory]
    [InlineData("\"abc\"", "abc")]
    [InlineData("12.345", "12.345")]
    [InlineData("-5", "-5")]
    [InlineData("1e40", "1e40")]
    [InlineData("""{"value":5}""", "value")]
    public async Task Unreadable_amount_is_kept_for_review(string json, string kept)
    {
        await CaptureJsonAsync($$"""{"merchant":"Test Bakery","amount":{{json}},"occurredAt":"{{Time}}"}""");

        var payment = await SinglePaymentAsync();
        Assert.Null(payment.AmountCents);
        Assert.True(payment.NeedsReview);
        Assert.Contains(kept, payment.RawText);
    }

    [Theory]
    [InlineData("""{"amount":"5,00 €"}""")]
    [InlineData("""{"merchant":"  ","amount":"5,00 €"}""")]
    [InlineData("""{"merchant":"Test Bakery","amount":"0"}""")]
    [InlineData("""{"merchant":"Test Bakery","amount":null}""")]
    [InlineData("""{"merchant":"Test Bakery","amount":"5,00 €","occurredAt":"yesterday"}""")]
    [InlineData("""{"merchant":"Test Bakery","amount":"5,00 €","occurredAt":"2026-12-26T12:00:00"}""")]
    [InlineData("{}")]
    public async Task Incomplete_payment_is_kept_for_review(string json)
    {
        await CaptureJsonAsync(json);

        Assert.True((await SinglePaymentAsync()).NeedsReview);
    }

    [Fact]
    public async Task Long_text_is_cut()
    {
        await CaptureAsync(new string('m', 5000), "abc");

        var payment = await SinglePaymentAsync();
        Assert.Equal(200, payment.Merchant!.Length);
        Assert.Equal(2000, payment.RawText!.Length);
    }

    [Fact]
    public async Task Date_is_local_to_the_phone()
    {
        await CaptureAsync("Test Bakery", "5,00 €", "2026-12-27T00:30:00+02:00");

        var payment = await SinglePaymentAsync();
        Assert.Equal(new DateOnly(2026, 12, 27), payment.Date);
        Assert.Equal(new DateTime(2026, 12, 26, 22, 30, 0, DateTimeKind.Utc), payment.OccurredUtc);
    }

    [Fact]
    public async Task Missing_time_uses_now_in_the_owners_time_zone()
    {
        _app.Clock.SetUtcNow(new DateTimeOffset(2026, 12, 26, 22, 30, 0, TimeSpan.Zero));

        await CaptureAsync("Test Bakery", "5,00 €", time: null);

        var payment = await SinglePaymentAsync();
        Assert.Equal(_app.Clock.GetUtcNow().UtcDateTime, payment.OccurredUtc);
        Assert.Equal(new DateOnly(2026, 12, 27), payment.Date);
        Assert.Null(payment.CaptureFingerprint);
        Assert.False(payment.NeedsReview);
    }

    [Fact]
    public async Task Payment_is_saved_even_if_the_phone_stops_waiting()
    {
        using var phoneGaveUp = new CancellationTokenSource();
        var key = await CreateKeyAsync();

        await _app.Server.SendAsync(context =>
        {
            context.Request.Method = "POST";
            context.Request.Scheme = "https";
            context.Request.Path = "/api/capture";
            context.Request.Headers["X-Capture-Key"] = key;
            context.Request.ContentType = "application/json";
            context.Request.Body = new BodyThenGone("""{"merchant":"Test Bakery","amount":"5,00 €"}""", phoneGaveUp);
            context.Features.Set<IHttpRequestBodyDetectionFeature>(new HasBody());
            context.RequestAborted = phoneGaveUp.Token;
        }, Token);

        Assert.True(phoneGaveUp.IsCancellationRequested);
        Assert.Equal(500, (await SinglePaymentAsync()).AmountCents);
    }

    [Fact]
    public async Task Same_capture_twice_is_saved_once()
    {
        Assert.Equal("saved", await CaptureAsync("Test Bakery", "€12.50"));
        Assert.Equal("already-saved", await CaptureAsync("Test Bakery", "€12.50"));

        await SinglePaymentAsync();
    }

    [Fact]
    public async Task Same_capture_at_the_same_moment_is_saved_once()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => CaptureAsync("Test Bakery", "€12.50")));

        Assert.Single(results, "saved");
        await SinglePaymentAsync();
    }

    [Fact]
    public async Task Same_shop_and_amount_at_another_time_is_saved_twice()
    {
        await CaptureAsync("Test Bakery", "€12.50");

        Assert.Equal("saved", await CaptureAsync("Test Bakery", "€12.50", "2026-12-26T12:00:01+02:00"));

        Assert.Equal(2, await CountAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("wrong")]
    public async Task Missing_or_wrong_key_gets_401(string? key)
    {
        using var response = await PhoneWith(key).PostAsJsonAsync("/api/capture", new { merchant = "Test Bakery" }, Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, await CountAsync());
    }

    [Fact]
    public async Task Without_a_key_nothing_is_accepted()
    {
        await using var app = new AppFactory();
        var phone = app.CreateHttpsClient();
        phone.DefaultRequestHeaders.Add("X-Capture-Key", "anything");

        using var response = await phone.PostAsJsonAsync("/api/capture", new { merchant = "Test Bakery" }, Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Key_opens_nothing_else()
    {
        using var read = await _phone.GetAsync("/api/capture-key", Token);
        using var replace = await _phone.PostAsync("/api/capture-key", null, Token);

        Assert.Equal(HttpStatusCode.Unauthorized, read.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, replace.StatusCode);
    }

    [Fact]
    public async Task Replacing_the_key_stops_the_old_one()
    {
        var newPhone = PhoneWith(await CreateKeyAsync());

        using var old = await _phone.PostAsJsonAsync("/api/capture", new { merchant = "Test Bakery" }, Token);
        using var current = await newPhone.PostAsJsonAsync("/api/capture", new { merchant = "Test Bakery" }, Token);

        Assert.Equal(HttpStatusCode.Unauthorized, old.StatusCode);
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
    }

    [Fact]
    public async Task Key_is_stored_only_as_a_hash()
    {
        var key = await CreateKeyAsync();

        await using var file = new FileStream(
            Path.Combine(_app.Folder, "app.db"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(file, Encoding.Latin1);
        var database = await reader.ReadToEndAsync(Token);

        Assert.True(key.Length >= 43);
        Assert.DoesNotContain(key, database);
        Assert.Contains(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))), database);
    }

    [Fact]
    public async Task Key_info_shows_when_it_was_created_and_used()
    {
        await using var fresh = new AppFactory();
        var owner = await fresh.CreateOwnerClientAsync();
        Assert.Equal(new CaptureKeyInfo(null, null), await owner.GetFromJsonAsync<CaptureKeyInfo>("/api/capture-key", Token));

        var created = _app.Clock.GetUtcNow().UtcDateTime;
        Assert.Equal(new CaptureKeyInfo(created, null), await _owner.GetFromJsonAsync<CaptureKeyInfo>("/api/capture-key", Token));

        _app.Clock.Advance(TimeSpan.FromHours(1));
        await CaptureAsync("Test Bakery", "€12.50");
        Assert.Equal(
            new CaptureKeyInfo(created, created.AddHours(1)),
            await _owner.GetFromJsonAsync<CaptureKeyInfo>("/api/capture-key", Token));
    }

    [Fact]
    public async Task Too_many_captures_return_429()
    {
        var phone = PhoneWith("wrong");
        for (var i = 0; i < 30; i++)
        {
            using var response = await phone.PostAsJsonAsync("/api/capture", new { }, Token);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        using var last = await phone.PostAsJsonAsync("/api/capture", new { }, Token);

        Assert.Equal(HttpStatusCode.TooManyRequests, last.StatusCode);
    }

    [Fact]
    public async Task Payment_details_never_appear_in_logs()
    {
        var key = await CreateKeyAsync();
        _phone = PhoneWith(key);
        await CaptureAsync("Secret Shop", "€98.76");
        await CaptureAsync("Secret Shop", "€98.76");
        await CaptureAsync("Secret Shop", "unreadable 98.76");

        var logs = _app.Logs.Text;

        Assert.Contains((await _app.WithDbAsync(db => db.Payments.OrderBy(p => p.Id).FirstAsync(Token))).Id.ToString(), logs);
        foreach (var secret in new[] { "Secret Shop", "98.76", "9876", "Test Card", key })
        {
            Assert.DoesNotContain(secret, logs);
        }
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private HttpClient PhoneWith(string? key)
    {
        var phone = _app.CreateHttpsClient();
        if (key is not null)
        {
            phone.DefaultRequestHeaders.Add("X-Capture-Key", key);
        }

        return phone;
    }

    private async Task<string> CreateKeyAsync()
    {
        using var response = await _owner.PostAsync("/api/capture-key", null, Token);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<NewCaptureKey>(Token))!.Key;
    }

    private Task<string> CaptureAsync(string merchant, string amount, string? time = Time) =>
        ReadStatusAsync(_phone.PostAsJsonAsync("/api/capture", new { merchant, amount, card = "Test Card", occurredAt = time }, Token));

    private Task<string> CaptureJsonAsync(string json) =>
        ReadStatusAsync(_phone.PostAsync("/api/capture", new StringContent(json, Encoding.UTF8, "application/json"), Token));

    private static async Task<string> ReadStatusAsync(Task<HttpResponseMessage> sending)
    {
        using var response = await sending;
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CaptureResponse>(Token))!.Status;
    }

    private Task<Payment> SinglePaymentAsync() => _app.WithDbAsync(db => db.Payments.AsNoTracking().SingleAsync(Token));

    private sealed class HasBody : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }

    /// <summary>A request whose sender disconnects as soon as the whole message has been read.</summary>
    private sealed class BodyThenGone(string json, CancellationTokenSource gone) : MemoryStream(Encoding.UTF8.GetBytes(json))
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await base.ReadAsync(buffer, CancellationToken.None);
            if (read == 0)
            {
                await gone.CancelAsync();
            }

            return read;
        }
    }

    private Task<int> CountAsync() => _app.WithDbAsync(db => db.Payments.CountAsync(Token));
}
