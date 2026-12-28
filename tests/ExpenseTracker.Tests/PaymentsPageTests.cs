using System.Net;
using System.Net.Http.Json;
using Bunit;
using ExpenseTracker.Web.Client;
using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Client.Layout;
using ExpenseTracker.Web.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;

namespace ExpenseTracker.Tests;

public sealed class PaymentsPageTests : BunitContext
{
    private readonly FakeServer _server = new();
    private readonly MainLayout _layout = new();

    public PaymentsPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices(options => options.PopoverOptions.CheckForPopoverProvider = false);
        Services.AddSingleton(new ApiClient(new HttpClient(_server) { BaseAddress = new Uri("https://localhost") }));
    }

    [Fact]
    public void Filters_in_the_address_are_used()
    {
        var page = RenderAt("payments?review=true&categoryId=2&search=shop%20one");

        page.WaitForAssertion(() => Assert.Contains("Result for shop one", page.Markup));
        Assert.Contains("review=true", _server.LastQuery);
        Assert.Contains("categoryId=2", _server.LastQuery);
        Assert.Equal("shop one", page.Find("input[type=search]").GetAttribute("value"));
        Assert.EndsWith("payments?review=true&categoryId=2&search=shop%20one", _layout.PaymentsUrl);
    }

    [Fact]
    public void Typing_searches_and_keeps_the_other_filters()
    {
        var page = RenderAt("payments?review=true");

        page.Find("input[type=search]").Input("bakery");

        page.WaitForAssertion(() => Assert.Contains("Result for bakery", page.Markup), TimeSpan.FromSeconds(5));
        Assert.Contains("review=true", _server.LastQuery);
        Assert.Contains("search=bakery", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void Late_answer_to_an_old_search_is_ignored()
    {
        var page = RenderAt("payments");
        var navigation = Services.GetRequiredService<NavigationManager>();
        _server.HoldOld = new TaskCompletionSource();

        navigation.NavigateTo("payments?search=old");
        page.WaitForAssertion(() => Assert.Contains("search=old", _server.LastQuery));
        navigation.NavigateTo("payments?search=new");
        page.WaitForAssertion(() => Assert.Contains("Result for new", page.Markup));
        _server.HoldOld.SetResult();

        page.WaitForAssertion(() => Assert.True(_server.OldAnswered));
        page.Render();
        Assert.Contains("Result for new", page.Markup);
        Assert.DoesNotContain("Result for old", page.Markup);
    }

    [Theory]
    [InlineData("payments?search=nothing", "No payments match.")]
    [InlineData("payments?review=true&search=nothing", "No payments match.")]
    public void Empty_result_offers_all_payments(string url, string message)
    {
        var page = RenderAt(url);

        page.WaitForAssertion(() => Assert.Contains(message, page.Markup));
        Assert.Contains("Show all", page.Markup);
    }

    private IRenderedComponent<Payments> RenderAt(string url)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(url);
        var page = Render<Payments>(p => p.AddCascadingValue(_layout));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("input[type=search]")));
        return page;
    }

    /// <summary>Stands in for the server. Each payment's shop repeats what was searched for.</summary>
    private sealed class FakeServer : HttpMessageHandler
    {
        public string LastQuery { get; private set; } = "";

        public TaskCompletionSource? HoldOld { get; set; }

        public bool OldAnswered { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/api/categories")
            {
                return Json(new CategoryItem[] { new(2, "Eating out", false), new(9, "Other", true) });
            }

            LastQuery = request.RequestUri.Query;
            var search = LastQuery.Split("search=") is [_, var text] ? Uri.UnescapeDataString(text.Split('&')[0]) : "";
            if (search == "old")
            {
                await HoldOld!.Task;
                OldAnswered = true;
            }

            PaymentItem[] items = search == "nothing"
                ? []
                : [new(Guid.NewGuid(), 500, $"Result for {search}", 9, "Other", new DateOnly(2026, 12, 20), null, null,
                    PaymentSource.Manual, false, null)];
            return Json(new PaymentPage(items, items.Length));
        }

        private static HttpResponseMessage Json<T>(T body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
    }
}
