extern alias web;

using System.Net;
using System.Net.Http.Json;
using ExpenseTracker.Web.Client;
using ExpenseTracker.Web.Client.Contracts;
using Microsoft.EntityFrameworkCore;
using web::ExpenseTracker.Web.Data;

namespace ExpenseTracker.Tests;

public sealed class DuplicateTests : IAsyncLifetime
{
    private readonly AppFactory _app = new();
    private HttpClient _owner = null!;
    private ApiClient _api = null!;

    public async ValueTask InitializeAsync()
    {
        _owner = await _app.CreateOwnerClientAsync();
        _api = new ApiClient(_owner);
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task Duplicates_require_sign_in()
    {
        var stranger = _app.CreateHttpsClient();

        using var list = await stranger.GetAsync("/api/duplicates", Token);
        using var dismiss = await stranger.PostAsJsonAsync(
            "/api/duplicates/dismiss", new DismissDuplicate(Guid.NewGuid(), Guid.NewGuid()), Token);

        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, dismiss.StatusCode);
    }

    [Theory]
    [InlineData("2026-12-20", 1)]
    [InlineData("2026-12-19", 1)]
    [InlineData("2026-12-21", 1)]
    [InlineData("2026-12-18", 0)]
    [InlineData("2026-12-22", 0)]
    public async Task Pairs_are_at_most_one_day_apart(string date, int expected)
    {
        await AddAsync(New(PaymentSource.ApplePay, "2026-12-20"), New(PaymentSource.Manual, date));

        Assert.Equal(expected, await CountAsync());
    }

    [Fact]
    public async Task One_day_apart_works_across_a_new_year()
    {
        await AddAsync(New(PaymentSource.Recurring, "2026-12-31"), New(PaymentSource.ApplePay, "2027-01-01"));

        Assert.Equal(1, await CountAsync());
    }

    [Theory]
    [InlineData(PaymentSource.ApplePay, PaymentSource.Manual, 1)]
    [InlineData(PaymentSource.ApplePay, PaymentSource.Recurring, 1)]
    [InlineData(PaymentSource.Recurring, PaymentSource.Manual, 1)]
    [InlineData(PaymentSource.ApplePay, PaymentSource.ApplePay, 0)]
    [InlineData(PaymentSource.Manual, PaymentSource.Manual, 0)]
    [InlineData(PaymentSource.Recurring, PaymentSource.Recurring, 0)]
    public async Task Only_payments_from_different_sources_are_pairs(PaymentSource one, PaymentSource other, int expected)
    {
        await AddAsync(New(one), New(other));

        Assert.Equal(expected, await CountAsync());
    }

    [Fact]
    public async Task Other_amounts_missing_amounts_and_deleted_payments_are_ignored()
    {
        var deleted = New(PaymentSource.Manual);
        deleted.DeletedUtc = deleted.CreatedUtc;
        await AddAsync(
            New(PaymentSource.ApplePay), New(PaymentSource.Manual, cents: 501), deleted,
            New(PaymentSource.ApplePay, cents: null), New(PaymentSource.Manual, cents: null));

        Assert.Equal(0, await CountAsync());
    }

    [Fact]
    public async Task Pair_shows_both_payments_newest_first()
    {
        var phone = New(PaymentSource.ApplePay);
        var typed = New(PaymentSource.Manual);
        await AddAsync(phone, typed, New(PaymentSource.ApplePay, "2026-12-10", 900), New(PaymentSource.Manual, "2026-12-10", 900));

        var pairs = await _api.GetDuplicatesAsync();

        Assert.Equal([500, 900], pairs.Select(p => p.First.AmountCents));
        Assert.Equal((phone.Id, typed.Id), (pairs[0].First.Id, pairs[0].Second.Id));
        Assert.Equal(await _api.GetPaymentAsync(typed.Id), pairs[0].Second);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Dismissed_pair_does_not_return(bool swapped)
    {
        var phone = New(PaymentSource.ApplePay);
        var typed = New(PaymentSource.Manual);
        await AddAsync(phone, typed);

        var (first, second) = swapped ? (typed.Id, phone.Id) : (phone.Id, typed.Id);
        await _api.DismissDuplicateAsync(first, second);
        await _api.DismissDuplicateAsync(first, second);
        await _api.DismissDuplicateAsync(second, first);
        Assert.Equal(0, await CountAsync());

        // A third payment is a new question.
        await AddAsync(New(PaymentSource.Recurring));
        Assert.Equal(2, await CountAsync());
    }

    [Fact]
    public async Task Pair_comes_back_when_a_deleted_payment_is_restored()
    {
        var phone = New(PaymentSource.ApplePay);
        await AddAsync(phone, New(PaymentSource.Manual));

        await _api.DeletePaymentAsync(phone.Id);
        Assert.Equal(0, await CountAsync());

        await _api.RestorePaymentAsync(phone.Id);
        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task Unknown_payments_cannot_be_dismissed()
    {
        var phone = New(PaymentSource.ApplePay);
        await AddAsync(phone);

        await Assert.ThrowsAsync<ApiException>(() => _api.DismissDuplicateAsync(phone.Id, Guid.NewGuid()));
        await Assert.ThrowsAsync<ApiException>(() => _api.DismissDuplicateAsync(phone.Id, phone.Id));
    }

    [Fact]
    public async Task Dismissal_does_not_block_removing_old_deleted_payments()
    {
        var phone = New(PaymentSource.ApplePay);
        var typed = New(PaymentSource.Manual);
        await AddAsync(phone, typed);
        await _api.DismissDuplicateAsync(phone.Id, typed.Id);
        await _api.DeletePaymentAsync(typed.Id);

        _app.Clock.Advance(TimeSpan.FromDays(31));
        await _api.LoginAsync(new LoginRequest(AppFactory.OwnerEmail, AppFactory.OwnerPassword));
        await _api.GetSummaryAsync();

        Assert.Equal(1, await _app.WithDbAsync(db => db.Payments.CountAsync(Token)));
        Assert.Equal(0, await _app.WithDbAsync(db => db.DuplicateDismissals.CountAsync(Token)));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Counts the pairs, and checks that the home screen shows the same number for any month.</summary>
    private async Task<int> CountAsync()
    {
        var count = (await _api.GetDuplicatesAsync()).Count;
        Assert.Equal(count, (await _api.GetSummaryAsync("2025-01")).DuplicateCount);
        return count;
    }

    private static Payment New(PaymentSource source, string date = "2026-12-20", long? cents = 500)
    {
        var day = DateOnly.Parse(date);
        var time = day.ToDateTime(new TimeOnly(10, 0), DateTimeKind.Utc);
        return new Payment
        {
            AmountCents = cents, Merchant = $"Test {source}", CategoryId = 1, Date = day,
            OccurredUtc = time, CreatedUtc = time, Source = source
        };
    }

    private Task AddAsync(params Payment[] payments) => _app.WithDbAsync(db =>
    {
        db.Payments.AddRange(payments);
        return db.SaveChangesAsync(Token);
    });
}
