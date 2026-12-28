extern alias web;

using System.Net;
using System.Net.Http.Json;
using ExpenseTracker.Web.Client;
using ExpenseTracker.Web.Client.Contracts;
using Microsoft.EntityFrameworkCore;
using web::ExpenseTracker.Web.Data;

namespace ExpenseTracker.Tests;

public sealed class SavePaymentTests : IAsyncLifetime
{
    private const int Groceries = 1, EatingOut = 2, Fallback = 9;

    private readonly AppFactory _app = new();
    private HttpClient _owner = null!;

    public async ValueTask InitializeAsync() => _owner = await _app.CreateOwnerClientAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task Saving_requires_sign_in()
    {
        var stranger = _app.CreateHttpsClient();
        var url = $"/api/payments/{Guid.NewGuid()}";

        foreach (var send in new Func<Task<HttpResponseMessage>>[]
        {
            () => stranger.GetAsync(url, Token),
            () => stranger.PostAsJsonAsync("/api/payments", new SavePayment(500), Token),
            () => stranger.PutAsJsonAsync(url, new SavePayment(500), Token),
            () => stranger.DeleteAsync(url, Token),
            () => stranger.PostAsync(url + "/restore", null, Token)
        })
        {
            using var response = await send();
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task Only_amount_is_required()
    {
        // 23:30 UTC is already the next day in Athens.
        _app.Clock.SetUtcNow(new DateTimeOffset(2026, 12, 26, 23, 30, 0, TimeSpan.Zero));

        var added = await AddAsync(new SavePayment(1250));

        Assert.Equal(
            new PaymentItem(added.Id, 1250, null, Fallback, "Other", new DateOnly(2026, 12, 27), null, null,
                PaymentSource.Manual, false, null),
            added);
        Assert.Equal(added, await GetAsync(added.Id));
    }

    [Fact]
    public async Task All_details_are_saved_without_extra_spaces()
    {
        var added = await AddAsync(new SavePayment(1250, " Test Bakery ", EatingOut, new DateOnly(2026, 12, 20), " Cash ", " For lunch "));

        Assert.Equal(
            new PaymentItem(added.Id, 1250, "Test Bakery", EatingOut, "Eating out", new DateOnly(2026, 12, 20), "Cash",
                "For lunch", PaymentSource.Manual, false, null),
            added);
    }

    [Fact]
    public async Task Blank_text_is_saved_as_missing()
    {
        var added = await AddAsync(new SavePayment(1250, "  ", EatingOut, null, "", " "));

        Assert.Null(added.Merchant);
        Assert.Null(added.PaidWith);
        Assert.Null(added.Note);
        Assert.Equal(0, await _app.WithDbAsync(db => db.MerchantRules.CountAsync(Token)));
    }

    [Fact]
    public async Task Chosen_category_is_remembered()
    {
        await AddAsync(new SavePayment(1250, "Test Bakery", EatingOut));

        Assert.Equal(EatingOut, (await AddAsync(new SavePayment(300, "test bakery"))).CategoryId);
    }

    [Fact]
    public async Task Changed_category_is_remembered_but_past_payments_stay()
    {
        var past = await AddAsync(new SavePayment(1250, "Test Bakery"));
        var changed = await AddAsync(new SavePayment(300, "Test Bakery"));

        await ChangeAsync(changed.Id, new SavePayment(300, "Test Bakery", Groceries));

        Assert.Equal(Fallback, (await GetAsync(past.Id)).CategoryId);
        Assert.Equal(Groceries, (await AddAsync(new SavePayment(500, "Test Bakery"))).CategoryId);
    }

    [Fact]
    public async Task Changing_without_a_category_or_date_keeps_them()
    {
        var added = await AddAsync(new SavePayment(1250, "Test Bakery", EatingOut, new DateOnly(2026, 12, 20)));

        await ChangeAsync(added.Id, new SavePayment(900, "New Shop"));

        var changed = await GetAsync(added.Id);
        Assert.Equal((900, "New Shop"), (changed.AmountCents, changed.Merchant));
        Assert.Equal((EatingOut, new DateOnly(2026, 12, 20)), (changed.CategoryId, changed.Date));
        Assert.Equal(Fallback, (await AddAsync(new SavePayment(100, "New Shop"))).CategoryId);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(100_000_001)]
    [InlineData(long.MaxValue)]
    public async Task Amount_must_be_between_1_cent_and_1_million_euros(long cents) =>
        await RejectAsync(new SavePayment(cents));

    [Theory]
    [InlineData(1)]
    [InlineData(100_000_000)]
    public async Task Smallest_and_largest_amounts_are_accepted(long cents) =>
        Assert.Equal(cents, (await AddAsync(new SavePayment(cents))).AmountCents);

    [Fact]
    public async Task Text_limits_are_enforced()
    {
        await RejectAsync(new SavePayment(500, Merchant: new string('a', 201)));
        await RejectAsync(new SavePayment(500, PaidWith: new string('a', 201)));
        await RejectAsync(new SavePayment(500, Note: new string('a', 1001)));

        await AddAsync(new SavePayment(500, new string('a', 200), null, null, new string('a', 200), new string('a', 1000)));
    }

    [Theory]
    [InlineData("0001-01-01")]
    [InlineData("1999-12-31")]
    [InlineData("2100-01-01")]
    public async Task Impossible_date_is_rejected(string date) =>
        await RejectAsync(new SavePayment(500, Date: DateOnly.Parse(date)));

    [Fact]
    public async Task Unknown_category_is_rejected() => await RejectAsync(new SavePayment(500, "Test Bakery", 999));

    [Fact]
    public async Task Editing_keeps_the_source_and_clears_review()
    {
        var id = await _app.WithDbAsync(async db =>
        {
            var time = _app.Clock.GetUtcNow().UtcDateTime;
            var payment = new Payment
            {
                CategoryId = Fallback, Date = new DateOnly(2026, 12, 26), OccurredUtc = time, CreatedUtc = time,
                Source = PaymentSource.ApplePay, NeedsReview = true, RawText = "Amount: abc"
            };
            db.Payments.Add(payment);
            await db.SaveChangesAsync(Token);
            return payment.Id;
        });

        await ChangeAsync(id, new SavePayment(1250, "Test Bakery"));

        var changed = await GetAsync(id);
        Assert.Equal(PaymentSource.ApplePay, changed.Source);
        Assert.False(changed.NeedsReview);
        Assert.Equal(1250, changed.AmountCents);
        Assert.Equal("Amount: abc", changed.RawText);
    }

    [Fact]
    public async Task List_follows_the_chosen_dates()
    {
        var moved = await AddAsync(new SavePayment(100, "Moved"));
        await AddAsync(new SavePayment(100, "Yesterday", Date: new DateOnly(2026, 12, 25)));
        await AddAsync(new SavePayment(100, "Today"));
        Assert.Equal(["Today", "Moved", "Yesterday"], await ShopsAsync());

        await ChangeAsync(moved.Id, new SavePayment(100, "Moved", Date: new DateOnly(2026, 12, 24)));

        Assert.Equal(["Today", "Yesterday", "Moved"], await ShopsAsync());
    }

    [Fact]
    public async Task Deleted_payment_can_be_restored()
    {
        var added = await AddAsync(new SavePayment(1250, "Test Bakery"));
        var url = $"/api/payments/{added.Id}";

        await ExpectAsync(HttpStatusCode.NoContent, () => _owner.DeleteAsync(url, Token));

        Assert.Empty(await ShopsAsync());
        await ExpectAsync(HttpStatusCode.NotFound, () => _owner.GetAsync(url, Token));
        await ExpectAsync(HttpStatusCode.NotFound, () => _owner.PutAsJsonAsync(url, new SavePayment(1), Token));

        await ExpectAsync(HttpStatusCode.NoContent, () => _owner.PostAsync(url + "/restore", null, Token));

        Assert.Equal(added, await GetAsync(added.Id));
    }

    [Fact]
    public async Task Unknown_id_returns_404()
    {
        var url = $"/api/payments/{Guid.NewGuid()}";

        await ExpectAsync(HttpStatusCode.NotFound, () => _owner.GetAsync(url, Token));
        await ExpectAsync(HttpStatusCode.NotFound, () => _owner.PutAsJsonAsync(url, new SavePayment(500), Token));
        await ExpectAsync(HttpStatusCode.NotFound, () => _owner.DeleteAsync(url, Token));
        await ExpectAsync(HttpStatusCode.NotFound, () => _owner.PostAsync(url + "/restore", null, Token));
        var error = await Assert.ThrowsAsync<ApiException>(() => new ApiClient(_owner).GetPaymentAsync(Guid.NewGuid()));
        Assert.Equal("This payment no longer exists.", error.Message);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<PaymentItem> AddAsync(SavePayment payment)
    {
        // The clock stands still, so move it a little to give each payment its own moment.
        _app.Clock.Advance(TimeSpan.FromSeconds(1));
        using var response = await _owner.PostAsJsonAsync("/api/payments", payment, Token);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PaymentItem>(Token))!;
    }

    private Task ChangeAsync(Guid id, SavePayment payment) => new ApiClient(_owner).ChangePaymentAsync(id, payment);

    private Task<PaymentItem> GetAsync(Guid id) => new ApiClient(_owner).GetPaymentAsync(id);

    private async Task<IEnumerable<string?>> ShopsAsync() =>
        (await new ApiClient(_owner).GetPaymentsAsync(0, 50)).Items.Select(p => p.Merchant);

    private async Task RejectAsync(SavePayment payment)
    {
        await ExpectAsync(HttpStatusCode.BadRequest, () => _owner.PostAsJsonAsync("/api/payments", payment, Token));
        Assert.Empty(await ShopsAsync());
    }

    private static async Task ExpectAsync(HttpStatusCode expected, Func<Task<HttpResponseMessage>> send)
    {
        using var response = await send();
        Assert.Equal(expected, response.StatusCode);
    }
}
