using System.Net;
using System.Net.Http.Json;
using Bunit;
using ExpenseTracker.Web.Client;
using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;

namespace ExpenseTracker.Tests;

public sealed class PaymentFormTests : BunitContext
{
    private static readonly Guid Known = Guid.NewGuid();

    private readonly FakeServer _server = new();

    public PaymentFormTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices(options => options.PopoverOptions.CheckForPopoverProvider = false);
        Services.AddSingleton(new ApiClient(new HttpClient(_server) { BaseAddress = new Uri("https://localhost") }));
    }

    [Theory]
    [InlineData("12,50", 1250)]
    [InlineData("12.50", 1250)]
    public void Comma_and_dot_amounts_are_accepted(string typed, long expected)
    {
        var form = RenderNew();

        Type(form, "Amount", typed);
        form.Find("form").Submit();

        form.WaitForAssertion(() => Assert.Equal(expected, Assert.Single(_server.Saved).AmountCents));
        Assert.Equal("https://localhost/payments", Services.GetRequiredService<NavigationManager>().Uri.Replace("http:", "https:"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    public void Invalid_amount_shows_a_message_and_does_not_save(string typed)
    {
        var form = RenderNew();

        Type(form, "Amount", typed);
        form.Find("form").Submit();

        form.WaitForAssertion(() => Assert.Contains("Enter an amount, such as 12,50.", form.Markup));
        Assert.Empty(_server.Saved);
    }

    [Fact]
    public void Save_cannot_be_pressed_twice()
    {
        var form = RenderNew();
        _server.Hold = new TaskCompletionSource();

        Type(form, "Amount", "5");
        form.Find("form").Submit();
        form.Find("form").Submit();
        _server.Hold.SetResult();

        form.WaitForAssertion(() => Assert.Single(_server.Saved));
        Assert.Equal(1, _server.SaveRequests);
    }

    [Fact]
    public void Expired_sign_in_keeps_typed_values()
    {
        var form = RenderNew();
        Type(form, "Amount", "12,50");
        Type(form, "Shop", "Test Bakery");
        _server.SignedIn = false;

        form.Find("form").Submit();
        form.WaitForAssertion(() => Assert.NotNull(Field(form, "Password")));
        Assert.Empty(_server.Saved);

        Type(form, "Email", "owner@example.com");
        Type(form, "Password", "test password 123");
        form.FindAll("form").Single(f => f.TextContent.Contains("Log in")).Submit();
        form.WaitForAssertion(() => Assert.Null(Field(form, "Password")));

        Assert.Equal("12,50", Field(form, "Amount")!.GetAttribute("value"));
        form.Find("form").Submit();
        form.WaitForAssertion(() => Assert.Equal("Test Bakery", Assert.Single(_server.Saved).Merchant));
    }

    [Fact]
    public void Category_that_was_not_chosen_is_left_to_the_server()
    {
        var form = RenderNew();

        Type(form, "Amount", "5");
        Type(form, "Shop", "Test Bakery");
        form.WaitForAssertion(() => Assert.Contains("Eating out", form.Markup));
        form.Find("form").Submit();

        form.WaitForAssertion(() => Assert.Null(Assert.Single(_server.Saved).CategoryId));
    }

    [Fact]
    public void Existing_payment_is_filled_in()
    {
        var form = Render<PaymentForm>(p => p.Add(f => f.Id, Known));

        form.WaitForAssertion(() => Assert.Equal("1.234,50", Field(form, "Amount")?.GetAttribute("value")));
        Assert.Equal("Old Shop", Field(form, "Shop")!.GetAttribute("value"));
        Assert.Equal("2026-12-20", Field(form, "Date")!.GetAttribute("value"));
        Assert.Contains("Amount: abc", form.Markup);
    }

    [Fact]
    public void Add_after_edit_starts_empty()
    {
        var form = Render<PaymentForm>(p => p.Add(f => f.Id, Known));
        form.WaitForAssertion(() => Assert.Equal("Old Shop", Field(form, "Shop")?.GetAttribute("value")));

        form.Render(p => p.Add(f => f.Id, null));

        form.WaitForAssertion(() => Assert.True(string.IsNullOrEmpty(Field(form, "Shop")!.GetAttribute("value"))));
        Assert.True(string.IsNullOrEmpty(Field(form, "Amount")!.GetAttribute("value")));
    }

    private IRenderedComponent<PaymentForm> RenderNew()
    {
        var form = Render<PaymentForm>();
        form.WaitForAssertion(() => Assert.NotNull(Field(form, "Amount")));
        return form;
    }

    private static void Type(IRenderedComponent<PaymentForm> form, string label, string text) =>
        (Field(form, label) ?? throw new InvalidOperationException($"No field {label}")).Change(text);

    /// <summary>Finds a field by its label, the way the owner does.</summary>
    private static AngleSharp.Dom.IElement? Field(IRenderedComponent<PaymentForm> form, string label)
    {
        var id = form.FindAll("label").FirstOrDefault(l => l.TextContent.TrimEnd('*') == label)?.GetAttribute("for");
        return id is null ? null : form.Find($"[id='{id}']");
    }

    /// <summary>Stands in for the server, so a test can delay it or end the session.</summary>
    private sealed class FakeServer : HttpMessageHandler
    {
        public List<SavePayment> Saved { get; } = [];

        public int SaveRequests { get; private set; }

        public bool SignedIn { get; set; } = true;

        public TaskCompletionSource? Hold { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/auth/login")
            {
                SignedIn = true;
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (!SignedIn)
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }

            if (request.Method != HttpMethod.Get)
            {
                SaveRequests++;
                await (Hold?.Task ?? Task.CompletedTask);
                Saved.Add((await request.Content!.ReadFromJsonAsync<SavePayment>(cancellationToken))!);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }

            var eatingOut = new CategoryItem(2, "Eating out", false);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = path switch
                {
                    "/api/categories" => JsonContent.Create<CategoryItem[]>([eatingOut, new(9, "Other", true)]),
                    "/api/categories/suggestion" => JsonContent.Create(eatingOut),
                    _ => JsonContent.Create(new PaymentItem(
                        Known, 123450, "Old Shop", 9, "Other", new DateOnly(2026, 12, 20), "Test Card", null,
                        PaymentSource.ApplePay, true, "Amount: abc"))
                }
            };
        }
    }
}
