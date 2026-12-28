using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Bunit;
using ExpenseTracker.Web.Client;
using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;

namespace ExpenseTracker.Tests;

public sealed class RecurringFormTests : BunitContext
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Now);

    private readonly FakeServer _server = new();

    public RecurringFormTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices(options => options.PopoverOptions.CheckForPopoverProvider = false);
        Services.AddSingleton(new ApiClient(new HttpClient(_server) { BaseAddress = new Uri("https://localhost") }));
    }

    [Fact]
    public void List_shows_how_often_and_the_next_date()
    {
        var list = Render<Recurring>();

        list.WaitForAssertion(() => Assert.Contains("Test Rent", list.Markup));
        Assert.Contains("500,00", list.Markup);
        Assert.Contains("Monthly", list.Markup);
        Assert.Contains("Next: 31 Dec 2026", list.Markup);
        Assert.Contains("recurring/1", list.Find(".payment-link").GetAttribute("href"));
    }

    [Fact]
    public void Paused_payment_shows_paused_instead_of_a_date()
    {
        _server.Items = [FakeServer.Rent with { IsPaused = true, NextDueDate = null }];
        var list = Render<Recurring>();

        list.WaitForAssertion(() => Assert.Contains("Paused", list.Markup));
        Assert.DoesNotContain("Next:", list.Markup);
        Assert.DoesNotContain("Ended", list.Markup);
    }

    [Fact]
    public void Ended_payment_shows_ended()
    {
        _server.Items = [FakeServer.Rent with { NextDueDate = null }];
        var list = Render<Recurring>();

        list.WaitForAssertion(() => Assert.Contains("Ended", list.Markup));
    }

    [Fact]
    public void New_payment_is_saved()
    {
        var form = RenderForm();

        Type(form, "Name", "Test Gym");
        Type(form, "Amount", "12,50");
        Type(form, "Start date", "2027-01-15");
        form.Find("form").Submit();

        form.WaitForAssertion(() => Assert.Equal(
            new SaveRecurring("Test Gym", 1250, 4, Frequency.Monthly, new DateOnly(2027, 1, 15)),
            Assert.Single(_server.Saved)));
        Assert.EndsWith("/recurring", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void Missing_name_and_amount_show_messages()
    {
        var form = RenderForm();

        form.Find("form").Submit();

        Assert.Contains("Enter a name, such as Rent.", form.Markup);
        Assert.Contains("Enter an amount, such as 12,50.", form.Markup);
        Assert.Empty(_server.Saved);
    }

    [Fact]
    public void Past_start_date_shows_how_many_payments_will_be_added()
    {
        var form = RenderForm();

        Type(form, "Start date", Text(Today.AddMonths(-2)));
        Assert.Contains("3 payments up to today will be added when you save.", form.Markup);

        Type(form, "Start date", Text(Today));
        Assert.Contains("Today's payment will be added when you save.", form.Markup);

        Type(form, "Start date", Text(Today.AddDays(1)));
        Assert.DoesNotContain("will be added when you save", form.Markup);
    }

    [Fact]
    public void End_before_start_shows_a_message()
    {
        var form = RenderForm();
        Type(form, "Name", "Test Gym");
        Type(form, "Amount", "5");
        Type(form, "Start date", "2027-01-15");
        Type(form, "End date (optional)", "2027-01-14");

        form.Find("form").Submit();

        Assert.Contains("The end date must not be before the start date.", form.Markup);
        Assert.Empty(_server.Saved);
    }

    [Theory]
    [InlineData("2027-01-28", false)]
    [InlineData("2027-01-29", true)]
    [InlineData("2027-01-31", true)]
    public void Late_days_explain_shorter_months(string start, bool explained)
    {
        var form = RenderForm();

        Type(form, "Start date", start);

        Assert.Equal(explained, form.Markup.Contains("Uses the last day in shorter months."));
    }

    [Fact]
    public void Existing_payment_is_filled_in_and_can_be_changed()
    {
        var form = RenderForm(1);
        Assert.Contains("Changes apply to future payments.", form.Markup);
        Assert.DoesNotContain("will be added when you save", form.Markup);
        Assert.Equal("500,00", Field(form, "Amount")!.GetAttribute("value"));

        Type(form, "Amount", "600");
        form.Find("form").Submit();

        form.WaitForAssertion(() => Assert.Equal(
            new SaveRecurring("Test Rent", 60000, 4, Frequency.Monthly, new DateOnly(2020, 1, 31), null, "Test Bank"),
            Assert.Single(_server.Saved)));
    }

    [Fact]
    public void Pausing_keeps_what_was_typed()
    {
        var form = RenderForm(1);
        Type(form, "Amount", "600");

        Button(form, "Pause").Click();

        form.WaitForAssertion(() => Assert.NotNull(Button(form, "Resume")));
        Assert.Contains("POST /api/recurring/1/pause", _server.Requests);
        Assert.Equal("600", Field(form, "Amount")!.GetAttribute("value"));

        Button(form, "Resume").Click();

        form.WaitForAssertion(() => Assert.Contains("POST /api/recurring/1/resume", _server.Requests));
    }

    [Theory]
    [InlineData("Delete", true)]
    [InlineData("Cancel", false)]
    public void Deleting_asks_first(string answer, bool deleted)
    {
        var dialogs = Render<MudDialogProvider>();
        var form = RenderForm(1);

        Button(form, "Delete recurring payment").Click();
        dialogs.WaitForAssertion(() => Assert.Contains("Past payments are kept.", dialogs.Markup));
        Assert.DoesNotContain("DELETE /api/recurring/1", _server.Requests);
        Button(dialogs, answer).Click();

        dialogs.WaitForAssertion(() => Assert.DoesNotContain("Past payments are kept.", dialogs.Markup));
        form.WaitForAssertion(() => Assert.Equal(deleted, _server.Requests.Contains("DELETE /api/recurring/1")));
    }

    [Fact]
    public void Payment_that_no_longer_exists_is_explained()
    {
        var form = Render<RecurringForm>(p => p.Add(f => f.Id, 999));

        form.WaitForAssertion(() => Assert.Contains("This recurring payment no longer exists.", form.Markup));
        Assert.Empty(form.FindAll("form"));
    }

    private IRenderedComponent<RecurringForm> RenderForm(int? id = null)
    {
        var form = Render<RecurringForm>(p => p.Add(f => f.Id, id));
        form.WaitForAssertion(() => Assert.NotNull(Field(form, "Amount")));
        return form;
    }

    private static string Text(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static void Type(IRenderedComponent<RecurringForm> form, string label, string text) =>
        (Field(form, label) ?? throw new InvalidOperationException($"No field {label}")).Change(text);

    private static AngleSharp.Dom.IElement Button<T>(IRenderedComponent<T> from, string text) where T : IComponent =>
        from.FindAll("button").Single(b => b.TextContent.Trim() == text);

    /// <summary>Finds a field by its label, the way the owner does.</summary>
    private static AngleSharp.Dom.IElement? Field(IRenderedComponent<RecurringForm> form, string label)
    {
        var id = form.FindAll("label").FirstOrDefault(l => l.TextContent.TrimEnd('*') == label)?.GetAttribute("for");
        return id is null ? null : form.Find($"[id='{id}']");
    }

    /// <summary>Stands in for the server and remembers what it was asked.</summary>
    private sealed class FakeServer : HttpMessageHandler
    {
        public static readonly RecurringItem Rent = new(
            1, "Test Rent", 50000, 4, "Home", "Test Bank", null, Frequency.Monthly,
            new DateOnly(2020, 1, 31), null, false, new DateOnly(2026, 12, 31));

        public List<RecurringItem> Items { get; set; } = [Rent];

        public List<SaveRecurring> Saved { get; } = [];

        public List<string> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Requests.Add($"{request.Method} {path}");
            if (request.Content is not null)
            {
                Saved.Add((await request.Content.ReadFromJsonAsync<SaveRecurring>(cancellationToken))!);
            }

            var home = new CategoryItem(4, "Home", false);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = path switch
                {
                    "/api/categories" => JsonContent.Create<CategoryItem[]>([home, new(9, "Other", true)]),
                    "/api/categories/suggestion" => JsonContent.Create(home),
                    _ => JsonContent.Create(Items)
                }
            };
        }
    }
}
