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

    [Theory]
    [InlineData("bakery", "Test Bakery")]
    [InlineData(" BAKERY ", "Test Bakery")]
    [InlineData("birthday", "Gift Shop")]
    [InlineData("ΦΟΥΡΝΟΣ", "Φούρνος")]
    [InlineData("φουρνος", "Φούρνος")]
    [InlineData("καφέ", "ΚΑΦΕ")]
    [InlineData("100%", "100% Juice")]
    [InlineData("a_b", "a_b")]
    public async Task Search_finds_shops_and_notes_ignoring_case_and_accents(string search, string expected)
    {
        var gift = NewPayment("Gift Shop", hour: 1);
        gift.Note = "For a Birthday";
        await AddAsync(
            gift, NewPayment("Test Bakery", hour: 2), NewPayment("Φούρνος", hour: 3), NewPayment("ΚΑΦΕ", hour: 4),
            NewPayment("100% Juice", hour: 5), NewPayment("100 Juice", hour: 6), NewPayment("a_b", hour: 7), NewPayment("axb", hour: 8));

        var page = await ListAsync($"?search={Uri.EscapeDataString(search)}");

        Assert.Equal(expected, Assert.Single(page.Items).Merchant);
        Assert.Equal(1, page.Total);
    }

    [Fact]
    public async Task Review_filter_shows_only_flagged_payments()
    {
        var flagged = NewPayment("Flagged", hour: 8);
        var deleted = NewPayment("Deleted", hour: 9);
        flagged.NeedsReview = deleted.NeedsReview = true;
        deleted.DeletedUtc = deleted.CreatedUtc;
        await AddAsync(flagged, deleted, NewPayment("Fine", hour: 10));

        Assert.Equal("Flagged", Assert.Single((await ListAsync("?review=true")).Items).Merchant);
        Assert.Equal(2, (await ListAsync("?review=false")).Total);
    }

    [Fact]
    public async Task Filters_combine()
    {
        var wanted = NewPayment("Shop wanted", hour: 1);
        var otherCategory = NewPayment("Shop A", hour: 2);
        var otherName = NewPayment("Bakery", hour: 3);
        var reviewed = NewPayment("Shop B", hour: 4);
        wanted.CategoryId = otherName.CategoryId = reviewed.CategoryId = 2;
        wanted.NeedsReview = otherCategory.NeedsReview = otherName.NeedsReview = true;
        await AddAsync(wanted, otherCategory, otherName, reviewed);

        Assert.Equal(3, (await ListAsync("?categoryId=2")).Total);
        Assert.Equal(["Shop B", "Shop wanted"], (await ListAsync("?categoryId=2&search=shop")).Items.Select(p => p.Merchant));
        Assert.Equal(["Shop wanted"], (await ListAsync("?categoryId=2&search=shop&review=true")).Items.Select(p => p.Merchant));
        Assert.Empty((await ListAsync("?categoryId=999")).Items);
    }

    [Fact]
    public async Task Search_results_have_pages()
    {
        await AddAsync([.. Enumerable.Range(0, 5).Select(i => NewPayment($"Shop {i}", hour: i)), NewPayment("Bakery", hour: 9)]);

        var page = await ListAsync("?search=shop&skip=2&take=2");

        Assert.Equal(["Shop 2", "Shop 1"], page.Items.Select(p => p.Merchant));
        Assert.Equal(5, page.Total);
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
