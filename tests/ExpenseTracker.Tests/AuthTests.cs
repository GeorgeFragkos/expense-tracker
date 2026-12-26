extern alias web;

using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpenseTracker.Web.Client.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ExpenseTracker.Tests;

public sealed class AuthTests : IAsyncLifetime
{
    private readonly AppFactory _app = new();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task Setup_creates_the_owner_and_signs_in()
    {
        var client = _app.CreateHttpsClient();
        Assert.Equal(new AuthState(NeedsSetup: true, SignedIn: false), await StateAsync(client));

        Assert.Equal(HttpStatusCode.NoContent, await SetUpAsync(client, AppFactory.ValidSetup));

        Assert.Equal(new AuthState(NeedsSetup: false, SignedIn: true), await StateAsync(client));
        Assert.Equal("Europe/Athens", await _app.WithDbAsync(db => db.Settings.Select(s => s.TimeZoneId).SingleAsync(Token)));
    }

    [Fact]
    public async Task Setup_with_wrong_code_is_rejected()
    {
        var client = _app.CreateHttpsClient();

        Assert.Equal(HttpStatusCode.Forbidden, await SetUpAsync(client, AppFactory.ValidSetup with { Code = "wrong" }));

        Assert.Equal(new AuthState(NeedsSetup: true, SignedIn: false), await StateAsync(client));
    }

    [Fact]
    public async Task Setup_without_configured_code_is_rejected()
    {
        await using var app = new AppFactory { Settings = { ["Setup:Code"] = "" } };

        Assert.Equal(HttpStatusCode.Forbidden, await SetUpAsync(app.CreateHttpsClient(), AppFactory.ValidSetup));
    }

    [Fact]
    public async Task Setup_works_once()
    {
        await _app.CreateOwnerClientAsync();

        Assert.Equal(HttpStatusCode.Conflict, await SetUpAsync(_app.CreateHttpsClient(), AppFactory.ValidSetup));
    }

    [Fact]
    public async Task Two_setups_at_once_create_one_owner()
    {
        var results = await Task.WhenAll(
            SetUpAsync(_app.CreateHttpsClient(), AppFactory.ValidSetup),
            SetUpAsync(_app.CreateHttpsClient(), AppFactory.ValidSetup with { Email = "other@example.com" }));

        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.Conflict], results.Order());
    }

    [Theory]
    [InlineData("short", "Europe/Athens")]
    [InlineData(AppFactory.OwnerPassword, "Nowhere/Unknown")]
    public async Task Setup_rejects_bad_details_and_can_be_tried_again(string password, string timeZone)
    {
        var client = _app.CreateHttpsClient();
        var bad = AppFactory.ValidSetup with { Password = password, TimeZoneId = timeZone };

        Assert.Equal(HttpStatusCode.BadRequest, await SetUpAsync(client, bad));
        Assert.Equal(HttpStatusCode.NoContent, await SetUpAsync(client, AppFactory.ValidSetup));
    }

    [Fact]
    public async Task Missing_details_are_rejected()
    {
        using var response = await _app.CreateHttpsClient().PostAsJsonAsync("/api/auth/login", new { }, Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_and_logout_work()
    {
        await _app.CreateOwnerClientAsync();
        var client = _app.CreateHttpsClient();

        Assert.Equal(HttpStatusCode.NoContent, await LoginAsync(client));
        Assert.True((await StateAsync(client)).SignedIn);

        using var response = await client.PostAsync("/api/auth/logout", null, Token);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False((await StateAsync(client)).SignedIn);
    }

    [Fact]
    public async Task Login_sets_a_protected_cookie()
    {
        await _app.CreateOwnerClientAsync();

        var cookie = await LoginCookieAsync(_app);

        Assert.StartsWith("__Host-expenses=", cookie);
        Assert.Contains("; secure", cookie);
        Assert.Contains("; httponly", cookie);
        Assert.Contains("; samesite=strict", cookie);
        Assert.Contains("; expires=Mon, 25 Jan 2027", cookie);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_look_the_same()
    {
        await _app.CreateOwnerClientAsync();
        var client = _app.CreateHttpsClient();

        using var wrongPassword = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(AppFactory.OwnerEmail, "wrong"), Token);
        using var unknownEmail = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("nobody@example.com", "wrong"), Token);

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal(await MessageAsync(wrongPassword), await MessageAsync(unknownEmail));
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_sign_in()
    {
        await _app.CreateOwnerClientAsync();
        var client = _app.CreateHttpsClient();
        for (var i = 0; i < 5; i++)
        {
            await LoginAsync(client, "wrong password");
        }

        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client));

        _app.Clock.Advance(TimeSpan.FromMinutes(14));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client));

        _app.Clock.Advance(TimeSpan.FromMinutes(1.1));
        Assert.Equal(HttpStatusCode.NoContent, await LoginAsync(client));
    }

    [Fact]
    public async Task Too_many_attempts_return_429()
    {
        var client = _app.CreateHttpsClient();
        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client));
    }

    [Fact]
    public async Task On_azure_each_visitor_has_their_own_limit()
    {
        await using var app = new AppFactory { Settings = { ["WEBSITE_SITE_NAME"] = "test-site" } };
        var client = app.CreateHttpsClient();
        for (var i = 0; i < 10; i++)
        {
            // Azure adds the real address last. The first one is made up by the visitor.
            Assert.Equal(HttpStatusCode.Unauthorized, await LoginFromAsync(client, $"198.51.100.{i}, 203.0.113.1:5000"));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginFromAsync(client, "198.51.100.99, 203.0.113.1:5001"));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginFromAsync(client, "203.0.113.2:5000"));
    }

    [Fact]
    public void Only_listed_endpoints_are_public()
    {
        // The shortcut cannot log in, so /api/capture checks its own key instead.
        string[] expected = ["/api/auth/login", "/api/auth/setup", "/api/auth/state", "/api/capture"];

        var api = _app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.TrimStart('/').StartsWith("api", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var open = api.Where(e =>
            e.Metadata.GetMetadata<IAllowAnonymous>() is not null || e.Metadata.GetMetadata<IAuthorizeData>() is null);

        Assert.Contains(api, e => e.RoutePattern.RawText == "/api/auth/logout");
        Assert.Equal(expected, open.Select(e => e.RoutePattern.RawText).Order());
    }

    [Fact]
    public void Our_own_endpoints_are_all_under_api()
    {
        var elsewhere = _app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<MethodInfo>()?.Module.Assembly == typeof(web::Program).Assembly)
            .Select(e => e.RoutePattern.RawText!)
            .Where(route => !route.StartsWith("/api/", StringComparison.Ordinal));

        Assert.Empty(elsewhere);
    }

    [Fact]
    public async Task Files_the_page_needs_are_public()
    {
        var client = _app.CreateHttpsClient();
        var page = await client.GetStringAsync("/", Token);
        var files = Regex.Matches(page, """[\w./-]*_framework/[\w.-]+\.js""").Select(m => m.Value).Distinct().ToList();

        // Without this file the whole page stays blank.
        Assert.Contains(files, f => f.Contains("resource-collection"));
        foreach (var file in files)
        {
            using var response = await client.GetAsync("/" + file.TrimStart('.', '/'), Token);
            Assert.True(response.IsSuccessStatusCode, $"{file}: {response.StatusCode}");
        }
    }

    [Fact]
    public async Task Signed_out_requests_get_401_without_a_page()
    {
        using var response = await _app.CreateHttpsClient().PostAsync("/api/auth/logout", null, Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync(Token));
    }

    [Theory]
    [InlineData("/no-such-page")]
    [InlineData("/api/no-such-endpoint")]
    public async Task Unknown_addresses_are_not_found(string address)
    {
        using var response = await _app.CreateHttpsClient().GetAsync(address, Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("text/plain")]
    [InlineData("application/x-www-form-urlencoded")]
    public async Task Login_ignores_bodies_that_other_sites_can_send(string contentType)
    {
        await _app.CreateOwnerClientAsync();
        var json = $$"""{"email":"{{AppFactory.OwnerEmail}}","password":"{{AppFactory.OwnerPassword}}"}""";
        using var content = new StringContent(json, new System.Net.Http.Headers.MediaTypeHeaderValue(contentType));

        using var response = await _app.CreateHttpsClient().PostAsync("/api/auth/login", content, Token);

        Assert.False(response.IsSuccessStatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Reset_replaces_the_password()
    {
        await _app.CreateOwnerClientAsync();
        var oldCookie = (await LoginCookieAsync(_app)).Split(';')[0];
        SqliteConnection.ClearAllPools();
        await using var app = new AppFactory { Folder = _app.Folder, KeepFolder = true, Settings = { ["Setup:AllowReset"] = "true" } };
        Assert.True(await IsSignedInWithAsync(app, oldCookie));
        Assert.True((await StateAsync(app.CreateHttpsClient())).NeedsSetup);

        // Old sessions are checked against the time they were issued, so time must have passed.
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        var wrongCode = AppFactory.ValidSetup with { Code = "wrong", Password = "new password 456" };
        Assert.Equal(HttpStatusCode.Forbidden, await SetUpAsync(app.CreateHttpsClient(), wrongCode));
        Assert.True(await IsSignedInWithAsync(app, oldCookie));

        Assert.Equal(HttpStatusCode.NoContent, await SetUpAsync(app.CreateHttpsClient(), wrongCode with { Code = AppFactory.SetupCode }));

        Assert.False(await IsSignedInWithAsync(app, oldCookie));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(app.CreateHttpsClient()));
        Assert.Equal(HttpStatusCode.NoContent, await LoginAsync(app.CreateHttpsClient(), "new password 456"));
        Assert.Equal(1, await app.WithDbAsync(db => db.Users.CountAsync(Token)));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<AuthState> StateAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<AuthState>("/api/auth/state", Token))!;

    private static async Task<HttpStatusCode> SetUpAsync(HttpClient client, SetupRequest request)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/setup", request, Token);
        return response.StatusCode;
    }

    private static async Task<HttpStatusCode> LoginAsync(HttpClient client, string password = AppFactory.OwnerPassword)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(AppFactory.OwnerEmail, password), Token);
        return response.StatusCode;
    }

    private static async Task<HttpStatusCode> LoginFromAsync(HttpClient client, string forwardedFor)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Headers = { { "X-Forwarded-For", forwardedFor }, { "X-Forwarded-Proto", "https" } },
            Content = JsonContent.Create(new LoginRequest(AppFactory.OwnerEmail, "wrong"))
        };
        using var response = await client.SendAsync(request, Token);
        return response.StatusCode;
    }

    private static async Task<string> LoginCookieAsync(AppFactory app)
    {
        using var response = await app.CreateHttpsClient().PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(AppFactory.OwnerEmail, AppFactory.OwnerPassword), Token);
        return Assert.Single(response.Headers.GetValues("Set-Cookie"));
    }

    private static async Task<bool> IsSignedInWithAsync(AppFactory app, string cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/state") { Headers = { { "Cookie", cookie } } };
        using var response = await app.CreateHttpsClient().SendAsync(request, Token);
        return (await response.Content.ReadFromJsonAsync<AuthState>(Token))!.SignedIn;
    }

    private static async Task<string?> MessageAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ProblemText>(Token))!.Detail;

    private sealed record ProblemText(string? Detail);
}
