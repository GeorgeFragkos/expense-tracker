extern alias web;

using System.Net;
using System.Net.Http.Json;
using ExpenseTracker.Web.Client;
using ExpenseTracker.Web.Client.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using web::ExpenseTracker.Web.Data;
using web::ExpenseTracker.Web.Features.Categories;

namespace ExpenseTracker.Tests;

public sealed class CategoryTests : IAsyncLifetime
{
    private const int Groceries = 1, EatingOut = 2, Fallback = 9;

    private readonly AppFactory _app = new();
    private HttpClient _owner = null!;

    public async ValueTask InitializeAsync() => _owner = await _app.CreateOwnerClientAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task Categories_require_sign_in()
    {
        var stranger = _app.CreateHttpsClient();

        foreach (var send in new Func<Task<HttpResponseMessage>>[]
        {
            () => stranger.GetAsync("/api/categories", Token),
            () => stranger.GetAsync("/api/categories/suggestion?merchant=Test", Token),
            () => stranger.PostAsJsonAsync("/api/categories", new SaveCategory("Pets"), Token),
            () => stranger.PutAsJsonAsync("/api/categories/1", new SaveCategory("Pets"), Token),
            () => stranger.DeleteAsync("/api/categories/1", Token)
        })
        {
            using var response = await send();
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task List_is_alphabetical_with_the_fallback_last()
    {
        await AddAsync("Zoo");

        Assert.Equal(
            ["Bills", "Eating out", "Fun", "Groceries", "Health", "Home", "Shopping", "Transport", "Zoo", "Other"],
            (await ListAsync()).Select(c => c.Name));
    }

    [Fact]
    public async Task Category_can_be_added_and_renamed()
    {
        var added = await AddAsync("  Pets ");
        Assert.Equal("Pets", added.Name);
        Assert.False(added.IsFallback);

        await RenameAsync(added.Id, HttpStatusCode.OK, "Animals");
        await RenameAsync(added.Id, HttpStatusCode.OK, "ANIMALS");

        Assert.Equal("ANIMALS", Assert.Single(await ListAsync(), c => c.Id == added.Id).Name);
    }

    [Theory]
    [InlineData("gROCERIES")]
    [InlineData(" Groceries ")]
    [InlineData("ΚΑΦΈΣ")]
    public async Task Duplicate_name_is_rejected(string name)
    {
        await AddAsync("Καφές");

        using var added = await _owner.PostAsJsonAsync("/api/categories", new SaveCategory(name), Token);

        Assert.Equal(HttpStatusCode.Conflict, added.StatusCode);
        await RenameAsync(EatingOut, HttpStatusCode.Conflict, name);
    }

    [Fact]
    public async Task Blank_or_over_50_character_name_is_rejected()
    {
        foreach (var name in new[] { "", "   ", new string('a', 51) })
        {
            using var added = await _owner.PostAsJsonAsync("/api/categories", new SaveCategory(name), Token);

            Assert.Equal(HttpStatusCode.BadRequest, added.StatusCode);
            await RenameAsync(EatingOut, HttpStatusCode.BadRequest, name);
        }

        await AddAsync(new string('a', 50));
    }

    [Fact]
    public async Task Unknown_category_returns_404()
    {
        await RenameAsync(999, HttpStatusCode.NotFound, "Pets");
        await DeleteAsync(999, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Fallback_category_cannot_be_deleted()
    {
        await DeleteAsync(Fallback, HttpStatusCode.Conflict);
        await RenameAsync(Fallback, HttpStatusCode.OK, "Everything else");

        Assert.Equal(new CategoryItem(Fallback, "Everything else", true), (await ListAsync())[^1]);
    }

    [Fact]
    public async Task Deleting_a_category_moves_its_payments_and_shops_to_the_fallback()
    {
        await RememberAsync("Test Bakery", EatingOut);
        await RememberAsync("Test Market", Groceries);
        await CaptureAsync("Test Bakery");
        await CaptureAsync("Test Market");

        // A deleted payment can still be restored, so it must move too.
        await _app.WithDbAsync(db => db.Payments.Where(p => p.Merchant == "Test Bakery")
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.DeletedUtc, _app.Clock.GetUtcNow().UtcDateTime), Token));

        await DeleteAsync(EatingOut, HttpStatusCode.NoContent);

        Assert.DoesNotContain(await ListAsync(), c => c.Id == EatingOut);
        Assert.Equal(Fallback, await CategoryOfAsync("Test Bakery"));
        Assert.Equal(Groceries, await CategoryOfAsync("Test Market"));
        Assert.Equal(Fallback, (await SuggestAsync("Test Bakery")).Id);
        Assert.Equal(Groceries, (await SuggestAsync("Test Market")).Id);
    }

    [Fact]
    public async Task Capture_uses_the_remembered_category()
    {
        await RememberAsync("Test Bakery", EatingOut);

        await CaptureAsync("test  bakery ");
        await CaptureAsync("Another Shop");

        Assert.Equal(EatingOut, await CategoryOfAsync("test  bakery"));
        Assert.Equal(Fallback, await CategoryOfAsync("Another Shop"));
    }

    [Fact]
    public async Task Remembering_does_not_change_past_payments()
    {
        await CaptureAsync("Test Bakery");

        await RememberAsync("Test Bakery", EatingOut);

        Assert.Equal(Fallback, await CategoryOfAsync("Test Bakery"));
    }

    [Fact]
    public async Task Newest_choice_for_a_shop_wins()
    {
        await RememberAsync("Test Bakery", Groceries);
        await RememberAsync("TEST BAKERY", EatingOut);

        Assert.Equal(new CategoryItem(EatingOut, "Eating out", false), await SuggestAsync("Test Bakery"));
        Assert.Equal(1, await _app.WithDbAsync(db => db.MerchantRules.CountAsync(Token)));
    }

    [Theory]
    [InlineData("?merchant=Unknown")]
    [InlineData("?merchant=")]
    [InlineData("")]
    public async Task Unknown_shop_gets_the_fallback(string query)
    {
        var suggestion = await _owner.GetFromJsonAsync<CategoryItem>("/api/categories/suggestion" + query, Token);

        Assert.Equal(Fallback, suggestion!.Id);
    }

    [Theory]
    [InlineData("Test Bakery", "TEST BAKERY")]
    [InlineData("  test \u00A0 bakery\t", "TEST BAKERY")]
    [InlineData("Φούρνος", "ΦΟΎΡΝΟΣ")]
    public void Key_ignores_case_and_extra_spaces(string merchant, string expected) =>
        Assert.Equal(expected, MerchantRules.Key(merchant));

    [Fact]
    public async Task Browser_app_can_manage_categories()
    {
        var api = new ApiClient(_owner);

        await api.AddCategoryAsync("Pets");
        var pets = Assert.Single(await api.GetCategoriesAsync(), c => c.Name == "Pets");
        await api.RenameCategoryAsync(pets.Id, "Animals");
        var error = await Assert.ThrowsAsync<ApiException>(() => api.AddCategoryAsync("animals"));
        await api.DeleteCategoryAsync(pets.Id);

        Assert.Equal("You already have a category with this name.", error.Message);
        Assert.DoesNotContain(await api.GetCategoriesAsync(), c => c.Id == pets.Id);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<List<CategoryItem>> ListAsync() =>
        (await _owner.GetFromJsonAsync<List<CategoryItem>>("/api/categories", Token))!;

    private async Task<CategoryItem> AddAsync(string name)
    {
        using var response = await _owner.PostAsJsonAsync("/api/categories", new SaveCategory(name), Token);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CategoryItem>(Token))!;
    }

    private async Task RenameAsync(int id, HttpStatusCode expected, string name)
    {
        using var response = await _owner.PutAsJsonAsync($"/api/categories/{id}", new SaveCategory(name), Token);
        Assert.Equal(expected, response.StatusCode);
    }

    private async Task DeleteAsync(int id, HttpStatusCode expected)
    {
        using var response = await _owner.DeleteAsync($"/api/categories/{id}", Token);
        Assert.Equal(expected, response.StatusCode);
    }

    private async Task<CategoryItem> SuggestAsync(string merchant) => (await _owner.GetFromJsonAsync<CategoryItem>(
        $"/api/categories/suggestion?merchant={Uri.EscapeDataString(merchant)}", Token))!;

    private async Task RememberAsync(string merchant, int categoryId)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MerchantRules>().RememberAsync(merchant, categoryId, Token);
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().SaveChangesAsync(Token);
    }

    private async Task CaptureAsync(string merchant)
    {
        var key = await new ApiClient(_owner).ReplaceCaptureKeyAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/capture")
        {
            Content = JsonContent.Create(new { merchant, amount = "5,00 €", occurredAt = "2026-12-26T12:00:00+02:00" })
        };
        request.Headers.Add("X-Capture-Key", key.Key);
        using var response = await _app.CreateHttpsClient().SendAsync(request, Token);
        response.EnsureSuccessStatusCode();
    }

    private Task<int> CategoryOfAsync(string merchant) => _app.WithDbAsync(db =>
        db.Payments.Where(p => p.Merchant == merchant).Select(p => p.CategoryId).SingleAsync(Token));
}
