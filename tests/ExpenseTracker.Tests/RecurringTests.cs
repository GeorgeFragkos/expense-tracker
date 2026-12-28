extern alias web;

using System.Net;
using System.Net.Http.Json;
using ExpenseTracker.Web.Client;
using ExpenseTracker.Web.Client.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using web::ExpenseTracker.Web.Data;
using web::ExpenseTracker.Web.Features.Recurring;

namespace ExpenseTracker.Tests;

/// <summary>The clock starts on 26 December 2026.</summary>
public sealed class RecurringTests : IAsyncLifetime
{
    private const int Home = 4, Bills = 5, Fallback = 9;

    private static readonly SaveRecurring Rent = new("Test Rent", 50000, Home, Frequency.Monthly, Day("2026-12-31"));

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
    public async Task Recurring_payments_require_sign_in()
    {
        var stranger = _app.CreateHttpsClient();

        await ExpectAsync(HttpStatusCode.Unauthorized, () => stranger.GetAsync("/api/recurring", Token));
        await ExpectAsync(HttpStatusCode.Unauthorized, () => stranger.PostAsJsonAsync("/api/recurring", Rent, Token));
        await ExpectAsync(HttpStatusCode.Unauthorized, () => stranger.PutAsJsonAsync("/api/recurring/1", Rent, Token));
        await ExpectAsync(HttpStatusCode.Unauthorized, () => stranger.DeleteAsync("/api/recurring/1", Token));
        await ExpectAsync(HttpStatusCode.Unauthorized, () => stranger.PostAsync("/api/recurring/1/pause", null, Token));
        await ExpectAsync(HttpStatusCode.Unauthorized, () => stranger.PostAsync("/api/recurring/1/resume", null, Token));
    }

    [Fact]
    public async Task Added_payment_is_listed_with_its_next_date()
    {
        var added = await AddAsync(Rent with { Merchant = " Test Rent ", PaidWith = " Bank ", Note = "  ", EndDate = Day("2027-12-31") });

        Assert.Equal(
            new RecurringItem(added.Id, "Test Rent", 50000, Home, "Home", "Bank", null, Frequency.Monthly,
                Day("2026-12-31"), Day("2027-12-31"), false, Day("2026-12-31")),
            added);
        Assert.Equal(added, Assert.Single(await ListAsync()));
    }

    [Fact]
    public async Task Missed_months_are_all_added_with_their_own_dates()
    {
        await AddAsync(Rent with { PaidWith = "Bank", Note = "Flat" });

        await MoveToAsync("2027-03-01");

        Assert.Equal(["2027-02-28", "2027-01-31", "2026-12-31"], await DatesAsync());
        var payment = (await PaymentsAsync())[0];
        Assert.Equal(
            (50000, "Test Rent", Home, "Bank", "Flat", PaymentSource.Recurring, false),
            (payment.AmountCents, payment.Merchant, payment.CategoryId, payment.PaidWith, payment.Note, payment.Source, payment.NeedsReview));
        Assert.Equal(Day("2027-03-31"), Assert.Single(await ListAsync()).NextDueDate);
    }

    [Fact]
    public async Task Summary_includes_payments_that_have_just_come_due()
    {
        await AddAsync(Rent);
        await MoveToAsync("2026-12-31");

        Assert.Equal(50000, (await _api.GetSummaryAsync()).TotalCents);
    }

    [Fact]
    public async Task Past_start_date_adds_the_earlier_payments_at_once()
    {
        var added = await AddAsync(Rent with { StartDate = Day("2026-10-26") });

        Assert.Equal(Day("2027-01-26"), added.NextDueDate);
        Assert.Equal(["2026-12-26", "2026-11-26", "2026-10-26"], await DatesAsync());
    }

    [Fact]
    public async Task Nothing_is_added_before_its_due_date()
    {
        await AddAsync(Rent);

        // 23:30 on the 30th in Athens.
        _app.Clock.SetUtcNow(new DateTimeOffset(2026, 12, 30, 21, 30, 0, TimeSpan.Zero));
        Assert.Empty(await DatesAsync());

        // 00:30 on the 31st in Athens, which is still the 30th in UTC.
        _app.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(["2026-12-31"], await DatesAsync());
    }

    [Fact]
    public async Task Running_twice_adds_nothing_new()
    {
        await AddAsync(Rent);
        await MoveToAsync("2027-01-31");

        await RunAsync();
        await RunAsync();

        Assert.Equal(["2027-01-31", "2026-12-31"], await DatesAsync());
    }

    [Fact]
    public async Task Two_runs_at_once_add_each_payment_once()
    {
        await AddAsync(Rent with { Frequency = Frequency.Weekly });
        await MoveToAsync("2027-06-30");

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(RunAsync, Token)));

        Assert.Equal(26, (await DatesAsync()).Distinct().Count());
        Assert.Equal(26, (await PaymentsAsync()).Count);
    }

    [Fact]
    public async Task End_date_is_included_and_then_stops()
    {
        await AddAsync(Rent with { EndDate = Day("2027-01-31") });

        await MoveToAsync("2027-05-01");

        Assert.Equal(["2027-01-31", "2026-12-31"], await DatesAsync());
        Assert.Null(Assert.Single(await ListAsync()).NextDueDate);
    }

    [Fact]
    public async Task Dates_inside_a_pause_are_skipped()
    {
        var rent = await AddAsync(Rent);

        // Due before the pause, but the app was not opened until now.
        await MoveToAsync("2027-01-10");
        await SendAsync(rent.Id, "pause");
        var paused = Assert.Single(await ListAsync());
        Assert.Equal((true, null), (paused.IsPaused, paused.NextDueDate));

        await MoveToAsync("2027-03-10");
        await SendAsync(rent.Id, "resume");
        var resumed = Assert.Single(await ListAsync());
        Assert.Equal((false, Day("2027-03-31")), (resumed.IsPaused, resumed.NextDueDate));

        await MoveToAsync("2027-04-01");
        Assert.Equal(["2027-03-31", "2026-12-31"], await DatesAsync());
    }

    [Fact]
    public async Task Pausing_and_resuming_on_a_due_date_adds_it_once()
    {
        var rent = await AddAsync(Rent with { StartDate = Day("2026-12-26") });

        await SendAsync(rent.Id, "pause");
        await SendAsync(rent.Id, "resume");

        Assert.Equal(["2026-12-26"], await DatesAsync());
        Assert.Equal(Day("2027-01-26"), Assert.Single(await ListAsync()).NextDueDate);
    }

    [Fact]
    public async Task Changing_a_paused_payment_keeps_it_paused()
    {
        var rent = await AddAsync(Rent);
        await SendAsync(rent.Id, "pause");

        await ChangeAsync(rent.Id, Rent with { AmountCents = 60000 });
        await MoveToAsync("2027-02-01");

        Assert.Empty(await DatesAsync());
        Assert.True(Assert.Single(await ListAsync()).IsPaused);
    }

    [Fact]
    public async Task Changing_the_amount_affects_only_future_payments()
    {
        var rent = await AddAsync(Rent);

        // The payment due on 31 December has not been added yet, but it is no longer a future one.
        await MoveToAsync("2027-01-10");
        await ChangeAsync(rent.Id, Rent with { AmountCents = 60000 });
        await MoveToAsync("2027-01-31");

        Assert.Equal([60000, 50000], (await PaymentsAsync()).Select(p => p.AmountCents));
    }

    [Fact]
    public async Task Changing_the_schedule_does_not_add_past_payments()
    {
        var rent = await AddAsync(Rent with { StartDate = Day("2026-12-26") });

        await ChangeAsync(rent.Id, Rent with { StartDate = Day("2026-06-26"), Frequency = Frequency.Weekly });

        Assert.Equal(["2026-12-26"], await DatesAsync());
        Assert.Equal(Day("2027-01-01"), Assert.Single(await ListAsync()).NextDueDate);
    }

    [Fact]
    public async Task Old_payment_can_be_changed_without_a_new_start_date()
    {
        var rent = await AddAsync(Rent);
        await MoveToAsync("2028-06-01");

        await ChangeAsync(rent.Id, Rent with { AmountCents = 60000 });

        Assert.Equal(60000, Assert.Single(await ListAsync()).AmountCents);
    }

    [Fact]
    public async Task Deleted_occurrence_does_not_come_back()
    {
        await AddAsync(Rent);
        await MoveToAsync("2026-12-31");
        await _api.DeletePaymentAsync((await PaymentsAsync())[0].Id);
        Assert.Empty(await DatesAsync());

        await MoveToAsync("2027-03-01");

        Assert.Equal(["2027-02-28", "2027-01-31"], await DatesAsync());
        Assert.Equal(2, await StoredCountAsync());
    }

    [Fact]
    public async Task Changed_occurrence_stays_changed()
    {
        await AddAsync(Rent);
        await MoveToAsync("2026-12-31");
        await _api.ChangePaymentAsync((await PaymentsAsync())[0].Id, new SavePayment(123, "Test Rent", Date: Day("2026-12-30")));

        await MoveToAsync("2027-01-01");

        var payment = Assert.Single(await PaymentsAsync());
        Assert.Equal((123, Day("2026-12-30")), (payment.AmountCents, payment.Date));
    }

    [Fact]
    public async Task Deleting_the_recurring_payment_keeps_past_ones()
    {
        var rent = await AddAsync(Rent);
        await MoveToAsync("2027-01-10");

        await ExpectAsync(HttpStatusCode.NoContent, () => _owner.DeleteAsync($"/api/recurring/{rent.Id}", Token));
        await MoveToAsync("2027-06-01");

        Assert.Empty(await ListAsync());
        Assert.Equal(["2026-12-31"], await DatesAsync());
        await ExpectAsync(HttpStatusCode.NotFound, () => _owner.PostAsync($"/api/recurring/{rent.Id}/resume", null, Token));
    }

    [Fact]
    public async Task Capture_also_adds_payments_that_are_due()
    {
        await AddAsync(Rent);
        await MoveToAsync("2026-12-31");

        await CaptureAsync();

        Assert.Equal(2, await StoredCountAsync());
    }

    [Fact]
    public async Task Capture_is_saved_even_if_catch_up_fails()
    {
        await AddAsync(Rent);
        await MoveToAsync("2026-12-31");
        await _app.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER Broken BEFORE INSERT ON Payments WHEN NEW.Source = 'Recurring' BEGIN SELECT RAISE(ABORT, 'broken'); END",
            Token));

        await CaptureAsync();

        Assert.Equal("Test Bakery", await _app.WithDbAsync(db => db.Payments.Select(p => p.Merchant).SingleAsync(Token)));
        Assert.Contains("Recurring payments could not be added", _app.Logs.Text);
        Assert.DoesNotContain("Test Rent", _app.Logs.Text);
    }

    [Fact]
    public async Task Payments_deleted_over_30_days_ago_are_removed()
    {
        await _api.AddPaymentAsync(new SavePayment(100, "Test Bakery"));
        await _api.AddPaymentAsync(new SavePayment(200, "Kept Shop"));
        await _api.DeletePaymentAsync((await PaymentsAsync()).Single(p => p.Merchant == "Test Bakery").Id);

        _app.Clock.Advance(TimeSpan.FromDays(29));
        await PaymentsAsync();
        Assert.Equal(2, await StoredCountAsync());

        _app.Clock.Advance(TimeSpan.FromDays(2));
        await PaymentsAsync();
        Assert.Equal(1, await StoredCountAsync());
    }

    [Fact]
    public async Task Deleting_a_category_moves_its_recurring_payments()
    {
        var kept = await AddAsync(Rent with { CategoryId = Bills });
        var deleted = await AddAsync(Rent with { CategoryId = Bills });
        await ExpectAsync(HttpStatusCode.NoContent, () => _owner.DeleteAsync($"/api/recurring/{deleted.Id}", Token));

        await _api.DeleteCategoryAsync(Bills);

        var item = Assert.Single(await ListAsync());
        Assert.Equal((kept.Id, Fallback, "Other"), (item.Id, item.CategoryId, item.CategoryName));
    }

    public static TheoryData<SaveRecurring> Invalid =>
    [
        Rent with { Merchant = "  " },
        Rent with { Merchant = new string('m', 201) },
        Rent with { AmountCents = 0 },
        Rent with { CategoryId = 999 },
        Rent with { Frequency = 0 },
        Rent with { StartDate = default },
        Rent with { StartDate = Day("2025-12-25") },
        Rent with { StartDate = Day("2100-01-01") },
        Rent with { EndDate = Day("2026-12-30") },
        Rent with { EndDate = Day("2100-01-01") },
        Rent with { Note = new string('n', 1001) }
    ];

    [Theory]
    [MemberData(nameof(Invalid))]
    public async Task Invalid_details_are_rejected(SaveRecurring request)
    {
        var rent = await AddAsync(Rent);

        await ExpectAsync(HttpStatusCode.BadRequest, () => _owner.PostAsJsonAsync("/api/recurring", request, Token));
        await ExpectAsync(HttpStatusCode.BadRequest, () => _owner.PutAsJsonAsync($"/api/recurring/{rent.Id}", request, Token));

        Assert.Equal(rent, Assert.Single(await ListAsync()));
    }

    [Fact]
    public async Task Start_can_be_exactly_one_year_ago()
    {
        await AddAsync(Rent with { StartDate = Day("2025-12-26") });

        Assert.Equal(13, (await DatesAsync()).Count);
    }

    [Fact]
    public async Task Unknown_id_returns_404()
    {
        await ExpectAsync(HttpStatusCode.NotFound, () => _owner.PutAsJsonAsync("/api/recurring/999", Rent, Token));
        await ExpectAsync(HttpStatusCode.NotFound, () => _owner.DeleteAsync("/api/recurring/999", Token));
        await ExpectAsync(HttpStatusCode.NotFound, () => _owner.PostAsync("/api/recurring/999/pause", null, Token));
        await ExpectAsync(HttpStatusCode.NotFound, () => _owner.PostAsync("/api/recurring/999/resume", null, Token));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DateOnly Day(string text) => DateOnly.Parse(text);

    /// <summary>Moves the clock to 9:00 UTC, and logs in again because a login ends after 30 days.</summary>
    private async Task MoveToAsync(string date)
    {
        _app.Clock.SetUtcNow(new DateTimeOffset(Day(date).ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero));
        await _api.LoginAsync(new LoginRequest(AppFactory.OwnerEmail, AppFactory.OwnerPassword));
    }

    private async Task RunAsync()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RecurringCatchUp>().RunAsync(Token);
    }

    private async Task<RecurringItem> AddAsync(SaveRecurring request)
    {
        using var response = await _owner.PostAsJsonAsync("/api/recurring", request, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RecurringItem>(Token))!;
    }

    private Task ChangeAsync(int id, SaveRecurring request) =>
        ExpectAsync(HttpStatusCode.NoContent, () => _owner.PutAsJsonAsync($"/api/recurring/{id}", request, Token));

    private Task SendAsync(int id, string action) =>
        ExpectAsync(HttpStatusCode.NoContent, () => _owner.PostAsync($"/api/recurring/{id}/{action}", null, Token));

    private async Task<List<RecurringItem>> ListAsync() =>
        (await _owner.GetFromJsonAsync<List<RecurringItem>>("/api/recurring", Token))!;

    private async Task<IReadOnlyList<PaymentItem>> PaymentsAsync() => (await _api.GetPaymentsAsync(0, 100)).Items;

    private async Task<List<string>> DatesAsync() =>
        [.. (await PaymentsAsync()).Select(p => p.Date.ToString("yyyy-MM-dd"))];

    /// <summary>Counts every stored payment, including deleted ones.</summary>
    private Task<int> StoredCountAsync() => _app.WithDbAsync(db => db.Payments.CountAsync(Token));

    private async Task CaptureAsync()
    {
        var phone = _app.CreateHttpsClient();
        phone.DefaultRequestHeaders.Add("X-Capture-Key", (await _api.ReplaceCaptureKeyAsync()).Key);
        using var response = await phone.PostAsJsonAsync("/api/capture", new { merchant = "Test Bakery", amount = "5,00 €" }, Token);
        response.EnsureSuccessStatusCode();
    }

    private static async Task ExpectAsync(HttpStatusCode expected, Func<Task<HttpResponseMessage>> send)
    {
        using var response = await send();
        Assert.Equal(expected, response.StatusCode);
    }
}
