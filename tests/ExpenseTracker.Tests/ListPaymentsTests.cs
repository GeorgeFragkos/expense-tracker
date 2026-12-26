extern alias web;

using System.Net;
using System.Net.Http.Json;
using ExpenseTracker.Web.Client.Contracts;
using web::ExpenseTracker.Web.Data;

namespace ExpenseTracker.Tests;

public sealed class ListPaymentsTests : IAsyncLifetime
{
    private readonly AppFactory _app = new();
    private HttpClient _owner = null!;

    public async ValueTask InitializeAsync() => _owner = await _app.CreateOwnerClientAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task List_requires_sign_in()
    {
        using var response = await _app.CreateHttpsClient().GetAsync("/api/payments", Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Newest_payment_comes_first()
    {
        await AddAsync(NewPayment("Old", hour: 8), NewPayment("Newest", hour: 12), NewPayment("Middle", hour: 10));

        var page = await ListAsync();

        Assert.Equal(["Newest", "Middle", "Old"], page.Items.Select(p => p.Merchant));
        Assert.Equal(3, page.Total);
    }

    [Fact]
    public async Task All_details_are_shown()
    {
        var payment = NewPayment("Test Bakery", hour: 8);
        payment.AmountCents = null;
        payment.NeedsReview = true;
        payment.RawText = "Amount: abc";
        payment.Note = "Test note";
        await AddAsync(payment);

        var item = Assert.Single((await ListAsync()).Items);

        Assert.Equal(
            new PaymentItem(
                payment.Id, null, "Test Bakery", 1, "Groceries", new DateOnly(2026, 12, 26), "Test Card", "Test note",
                PaymentSource.ApplePay, true, "Amount: abc"),
            item);
    }

    [Fact]
    public async Task Deleted_payments_are_hidden()
    {
        var deleted = NewPayment("Deleted", hour: 9);
        deleted.DeletedUtc = deleted.CreatedUtc;
        await AddAsync(NewPayment("Kept", hour: 8), deleted);

        var page = await ListAsync();

        Assert.Equal("Kept", Assert.Single(page.Items).Merchant);
        Assert.Equal(1, page.Total);
    }

    [Fact]
    public async Task Pages_follow_each_other()
    {
        await AddAsync([.. Enumerable.Range(0, 5).Select(i => NewPayment($"P{i}", hour: i))]);

        Assert.Equal(["P4", "P3"], (await ListAsync("?skip=0&take=2")).Items.Select(p => p.Merchant));
        Assert.Equal(["P2", "P1"], (await ListAsync("?skip=2&take=2")).Items.Select(p => p.Merchant));
    }

    [Theory]
    [InlineData("", 50)]
    [InlineData("?take=1000", 100)]
    [InlineData("?take=-1", 1)]
    [InlineData("?skip=-5&take=100", 100)]
    public async Task Take_is_limited_to_100(string query, int expected)
    {
        await AddAsync([.. Enumerable.Range(0, 101).Select(i => NewPayment($"P{i}", hour: 8))]);

        var page = await ListAsync(query);

        Assert.Equal(expected, page.Items.Count);
        Assert.Equal(101, page.Total);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Payment NewPayment(string merchant, int hour)
    {
        var time = new DateTime(2026, 12, 26, hour, 0, 0, DateTimeKind.Utc);
        return new Payment
        {
            AmountCents = 1250,
            Merchant = merchant,
            CategoryId = 1,
            Date = DateOnly.FromDateTime(time),
            OccurredUtc = time,
            PaidWith = "Test Card",
            Source = PaymentSource.ApplePay,
            CreatedUtc = time
        };
    }

    private Task AddAsync(params Payment[] payments) => _app.WithDbAsync(db =>
    {
        db.Payments.AddRange(payments);
        return db.SaveChangesAsync(Token);
    });

    private async Task<PaymentPage> ListAsync(string query = "") =>
        (await _owner.GetFromJsonAsync<PaymentPage>("/api/payments" + query, Token))!;
}
