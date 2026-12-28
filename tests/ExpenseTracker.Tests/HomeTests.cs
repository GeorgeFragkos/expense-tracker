using System.Net;
using System.Net.Http.Json;
using Bunit;
using ExpenseTracker.Web.Client;
using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;

namespace ExpenseTracker.Tests;

public sealed class HomeTests : BunitContext
{
    private readonly FakeServer _server = new();

    public HomeTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(new ApiClient(new HttpClient(_server) { BaseAddress = new Uri("https://localhost") }));
    }

    [Fact]
    public void Shows_this_month_with_its_total_and_categories()
    {
        var home = RenderHome();

        Assert.Contains("December 2026", home.Find("h1").TextContent);
        Assert.Contains("1.234,50\u00A0€", home.Markup);
        Assert.Equal(["Groceries", "Pets"], home.FindAll(".category-totals .category-name").Select(n => n.TextContent));
        Assert.Contains("2 payments need review", home.Markup);
        Assert.NotNull(home.Find("a[href='settings/downloads']"));
        Assert.Equal("1 possible duplicate", home.Find("a[href=duplicates]").TextContent.Trim());
    }

    [Fact]
    public void Can_go_back_but_not_past_this_month()
    {
        var home = RenderHome();
        Assert.True(home.Find("[aria-label='Later month']").HasAttribute("disabled"));

        home.Find("[aria-label='Earlier month']").Click();

        home.WaitForAssertion(() => Assert.Contains("November 2026", home.Find("h1").TextContent));
        Assert.False(home.Find("[aria-label='Later month']").HasAttribute("disabled"));
        Assert.Contains("No payments this month", home.Markup);
        Assert.Empty(home.FindAll("a[href=duplicates]"));
        Assert.Empty(home.FindAll("a[href='settings/downloads']"));

        home.Find("[aria-label='Later month']").Click();

        home.WaitForAssertion(() => Assert.Contains("December 2026", home.Find("h1").TextContent));
        Assert.True(home.Find("[aria-label='Later month']").HasAttribute("disabled"));
    }

    private IRenderedComponent<Home> RenderHome()
    {
        var home = Render<Home>();
        home.WaitForAssertion(() => Assert.Contains("December 2026", home.Markup));
        return home;
    }

    /// <summary>Stands in for the server. Its current month is December 2026, the only one with payments.</summary>
    private sealed class FakeServer : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var month = request.RequestUri!.Query is { Length: > 0 } query ? query["?month=".Length..] : "2026-12";
            var summary = month == "2026-12"
                ? new MonthSummary(
                    month, 123450, [new(1, "Groceries", 100000), new(12, "Pets", 23450)],
                    [new(Guid.NewGuid(), 23450, "Test Shop", 12, "Pets", new DateOnly(2026, 12, 20), null, null,
                        PaymentSource.Manual, false, null)],
                    2, 1, true)
                : new MonthSummary(month, 0, [], [], 0, 0, false);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(summary) });
        }
    }
}
