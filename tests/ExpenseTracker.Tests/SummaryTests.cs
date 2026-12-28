extern alias web;

using System.Net;
using ExpenseTracker.Web.Client;
using ExpenseTracker.Web.Client.Contracts;
using web::ExpenseTracker.Web.Data;

namespace ExpenseTracker.Tests;

public sealed class SummaryTests : IAsyncLifetime
{
    private const int Groceries = 1, EatingOut = 2, Transport = 3;

    private readonly AppFactory _app = new();
    private ApiClient _api = null!;
    private HttpClient _owner = null!;

    public async ValueTask InitializeAsync()
    {
        _owner = await _app.CreateOwnerClientAsync();
        _api = new ApiClient(_owner);
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task Summary_requires_sign_in()
    {
        using var response = await _app.CreateHttpsClient().GetAsync("/api/summary", Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Total_covers_only_that_month()
    {
        await AddAsync(
            NewPayment(1, "2026-11-30"), NewPayment(20, "2026-12-01"), NewPayment(300, "2026-12-31"), NewPayment(4000, "2027-01-01"));

        Assert.Equal(1, (await _api.GetSummaryAsync("2026-11")).TotalCents);
        Assert.Equal(320, (await _api.GetSummaryAsync("2026-12")).TotalCents);
        Assert.Equal(4000, (await _api.GetSummaryAsync("2027-01")).TotalCents);
        Assert.Equal(2, (await _api.GetSummaryAsync("2026-12")).Latest.Count);
    }

    [Fact]
    public async Task Month_without_payments_is_empty()
    {
        var summary = await _api.GetSummaryAsync("2025-02");

        Assert.Equal(("2025-02", 0, 0), (summary.Month, summary.TotalCents, summary.NeedsReviewCount));
        Assert.Empty(summary.Categories);
        Assert.Empty(summary.Latest);
    }

    [Fact]
    public async Task Deleted_and_missing_amounts_are_not_counted()
    {
        var deleted = NewPayment(500, "2026-12-10", EatingOut);
        deleted.DeletedUtc = deleted.CreatedUtc;
        await AddAsync(NewPayment(100, "2026-12-10"), deleted, NewPayment(null, "2026-12-10", Transport));

        var summary = await _api.GetSummaryAsync("2026-12");

        Assert.Equal(100, summary.TotalCents);
        Assert.Equal(Groceries, Assert.Single(summary.Categories).CategoryId);
        Assert.Equal(2, summary.Latest.Count);
    }

    [Fact]
    public async Task Categories_are_sorted_by_amount()
    {
        await AddAsync(
            NewPayment(100, "2026-12-10", Transport), NewPayment(200, "2026-12-11", Groceries),
            NewPayment(350, "2026-12-12", EatingOut), NewPayment(200, "2026-12-13", Transport));

        Assert.Equal(
            [new(EatingOut, "Eating out", 350), new(Transport, "Transport", 300), new(Groceries, "Groceries", 200)],
            (await _api.GetSummaryAsync("2026-12")).Categories);
    }

    [Fact]
    public async Task Latest_shows_at_most_10()
    {
        await AddAsync([.. Enumerable.Range(1, 12).Select(day => NewPayment(day, $"2026-12-{day:00}"))]);

        var latest = (await _api.GetSummaryAsync("2026-12")).Latest;

        Assert.Equal([12, 11, 10, 9, 8, 7, 6, 5, 4, 3], latest.Select(p => p.AmountCents));
    }

    [Fact]
    public async Task Review_count_covers_all_months()
    {
        var old = NewPayment(100, "2026-10-01");
        var recent = NewPayment(null, "2026-12-01");
        var deleted = NewPayment(null, "2026-12-02");
        old.NeedsReview = recent.NeedsReview = deleted.NeedsReview = true;
        deleted.DeletedUtc = deleted.CreatedUtc;
        await AddAsync(old, recent, deleted, NewPayment(100, "2026-12-03"));

        Assert.Equal(2, (await _api.GetSummaryAsync("2026-12")).NeedsReviewCount);
    }

    [Fact]
    public async Task Missing_month_means_this_month()
    {
        // 23:30 UTC on the last day is already January in Athens.
        _app.Clock.SetUtcNow(new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero));

        Assert.Equal("2027-01", (await _api.GetSummaryAsync()).Month);
    }

    [Theory]
    [InlineData("2026-13")]
    [InlineData("2026-1")]
    [InlineData("0000-01")]
    [InlineData("december")]
    [InlineData("2026-12-01")]
    public async Task Invalid_month_returns_400(string month)
    {
        using var response = await _owner.GetAsync($"/api/summary?month={month}", Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("0001-01")]
    [InlineData("9999-12")]
    public async Task First_and_last_months_do_not_fail(string month) =>
        Assert.Equal(0, (await _api.GetSummaryAsync(month)).TotalCents);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Payment NewPayment(long? cents, string date, int categoryId = Groceries)
    {
        var day = DateOnly.Parse(date);
        var time = day.ToDateTime(new TimeOnly(10, 0), DateTimeKind.Utc);
        return new Payment
        {
            AmountCents = cents, Merchant = "Test Shop", CategoryId = categoryId, Date = day, OccurredUtc = time, CreatedUtc = time
        };
    }

    private Task AddAsync(params Payment[] payments) => _app.WithDbAsync(db =>
    {
        db.Payments.AddRange(payments);
        return db.SaveChangesAsync(Token);
    });
}
