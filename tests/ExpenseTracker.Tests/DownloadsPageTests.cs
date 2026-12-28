using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Bunit;
using ExpenseTracker.Web.Client;
using ExpenseTracker.Web.Client.Contracts;
using ExpenseTracker.Web.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;

namespace ExpenseTracker.Tests;

public sealed class DownloadsPageTests : BunitContext
{
    private readonly FakeServer _server = new();
    private readonly BunitJSModuleInterop _module;

    public DownloadsPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _module = JSInterop.SetupModule("./save-file.js");
        Services.AddMudServices();
        Services.AddSingleton(new ApiClient(new HttpClient(_server) { BaseAddress = new Uri("https://localhost") }));
    }

    [Fact]
    public void Saved_copy_is_confirmed()
    {
        var page = RenderPage();
        _module.Setup<string>("saveFile", _ => true).SetResult("saved");

        Click(page, "Download full copy");

        page.WaitForAssertion(() => Assert.True(_server.Confirmed));
        page.WaitForAssertion(() => Assert.DoesNotContain("never", page.Markup));
        Assert.Equal("copy.db", _module.Invocations["saveFile"].Single().Arguments[0]);
    }

    [Fact]
    public void Cancelled_copy_is_not_confirmed()
    {
        var page = RenderPage();
        _module.Setup<string>("saveFile", _ => true).SetResult("cancelled");

        Click(page, "Download full copy");

        page.WaitForAssertion(() => Assert.Contains("was not saved", page.Markup));
        Assert.False(_server.Confirmed);
    }

    [Fact]
    public void Asks_for_another_tap_when_the_phone_needs_one()
    {
        var page = RenderPage();
        var save = _module.Setup<string>("saveFile", _ => true);
        save.SetResult("tap");

        Click(page, "Download full copy");
        page.WaitForAssertion(() => Assert.Contains("Save file", page.Markup));
        Assert.False(_server.Confirmed);

        save.SetResult("saved");
        Click(page, "Save file");

        page.WaitForAssertion(() => Assert.True(_server.Confirmed));
        Assert.Equal(1, _server.Downloads);
    }

    [Fact]
    public void Spreadsheet_file_does_not_count_as_a_backup()
    {
        var page = RenderPage();
        _module.Setup<string>("saveFile", _ => true).SetResult("saved");

        Click(page, "Download spreadsheet file");

        page.WaitForAssertion(() => Assert.Single(_module.Invocations["saveFile"]));
        Assert.False(_server.Confirmed);
    }

    private IRenderedComponent<Downloads> RenderPage()
    {
        var page = Render<Downloads>();
        page.WaitForAssertion(() => Assert.Contains("never", page.Markup));
        return page;
    }

    private static void Click(IRenderedComponent<Downloads> page, string text) =>
        page.FindAll("button").Single(b => b.TextContent.Trim() == text).Click();

    /// <summary>Stands in for the server.</summary>
    private sealed class FakeServer : HttpMessageHandler
    {
        public bool Confirmed { get; private set; }

        public int Downloads { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            HttpContent content = JsonContent.Create(
                new SettingsInfo("Europe/Athens", Confirmed ? new DateTime(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc) : null));
            switch (request.RequestUri!.AbsolutePath)
            {
                case "/api/export/database/saved":
                    Confirmed = true;
                    break;
                case "/api/export/csv" or "/api/export/database":
                    Downloads++;
                    content = new ByteArrayContent([1, 2, 3]);
                    content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileNameStar = "copy.db" };
                    break;
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }
}
