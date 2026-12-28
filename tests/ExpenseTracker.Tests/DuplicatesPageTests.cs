using System.Net;
using System.Net.Http.Json;
using Bunit;
using ExpenseTracker.Web.Client;
using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;

namespace ExpenseTracker.Tests;

public sealed class DuplicatesPageTests : BunitContext
{
    private readonly FakeServer _server = new();

    public DuplicatesPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(new ApiClient(new HttpClient(_server) { BaseAddress = new Uri("https://localhost") }));
    }

    [Fact]
    public void Shows_both_payments()
    {
        var page = RenderPage();

        Assert.Contains("Phone Shop", page.Markup);
        Assert.Contains("Apple Pay", page.Markup);
        Assert.Contains("Typed Shop", page.Markup);
        Assert.Contains("Manual", page.Markup);
    }

    [Fact]
    public void Keep_both_dismisses_the_pair()
    {
        var page = RenderPage();

        page.FindAll("button").Single(b => b.TextContent.Trim() == "Keep both").Click();

        page.WaitForAssertion(() => Assert.Contains("No possible duplicates.", page.Markup));
        Assert.Equal(new DismissDuplicate(_server.Phone.Id, _server.Typed.Id), _server.Dismissed);
        Assert.Null(_server.Deleted);
    }

    [Fact]
    public void Deleting_one_deletes_only_that_payment()
    {
        var page = RenderPage();

        page.Find("[aria-label='Delete Typed Shop, Manual']").Click();

        page.WaitForAssertion(() => Assert.Contains("No possible duplicates.", page.Markup));
        Assert.Equal($"/api/payments/{_server.Typed.Id}", _server.Deleted);
        Assert.Null(_server.Dismissed);
    }

    private IRenderedComponent<Duplicates> RenderPage()
    {
        var page = Render<Duplicates>();
        page.WaitForAssertion(() => Assert.Contains("Phone Shop", page.Markup));
        return page;
    }

    /// <summary>Stands in for the server. The pair is gone after either choice.</summary>
    private sealed class FakeServer : HttpMessageHandler
    {
        public PaymentItem Phone { get; } = New("Phone Shop", PaymentSource.ApplePay);

        public PaymentItem Typed { get; } = New("Typed Shop", PaymentSource.Manual);

        public DismissDuplicate? Dismissed { get; private set; }

        public string? Deleted { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Post)
            {
                Dismissed = await request.Content!.ReadFromJsonAsync<DismissDuplicate>(cancellationToken);
            }
            else if (request.Method == HttpMethod.Delete)
            {
                Deleted = request.RequestUri!.AbsolutePath;
            }

            DuplicatePair[] pairs = Dismissed is null && Deleted is null ? [new(Phone, Typed)] : [];
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(pairs) };
        }

        private static PaymentItem New(string shop, PaymentSource source) => new(
            Guid.NewGuid(), 500, shop, 9, "Other", new DateOnly(2026, 12, 20), null, null, source, false, null);
    }
}
