using ExpenseTracker.Web.Client;
using ExpenseTracker.Web.Client.Contracts;

namespace ExpenseTracker.Tests;

public sealed class ApiClientTests : IAsyncLifetime
{
    private readonly AppFactory _app = new();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task Signed_out_calls_ask_for_sign_in()
    {
        var api = new ApiClient(_app.CreateHttpsClient());

        await Assert.ThrowsAsync<SignInRequiredException>(api.LogoutAsync);
    }

    [Fact]
    public async Task Wrong_password_shows_the_servers_message()
    {
        var api = new ApiClient(_app.CreateHttpsClient());

        var error = await Assert.ThrowsAsync<ApiException>(() => api.LoginAsync(new LoginRequest("a@example.com", "wrong")));

        Assert.StartsWith("The email or password is wrong.", error.Message);
    }

    [Fact]
    public async Task Too_many_tries_are_explained()
    {
        var api = new ApiClient(_app.CreateHttpsClient());
        for (var i = 0; i < 10; i++)
        {
            await Assert.ThrowsAsync<ApiException>(() => api.LoginAsync(new LoginRequest("a@example.com", "wrong")));
        }

        var error = await Assert.ThrowsAsync<ApiException>(() => api.LoginAsync(new LoginRequest("a@example.com", "wrong")));

        Assert.Equal("Too many tries. Wait a minute, then try again.", error.Message);
    }

    [Fact]
    public async Task Invalid_details_never_show_an_empty_message()
    {
        var api = new ApiClient(_app.CreateHttpsClient());

        var error = await Assert.ThrowsAsync<ApiException>(() => api.SetUpAsync(AppFactory.ValidSetup with { Email = "not an email" }));

        Assert.Equal("Check the details, then try again.", error.Message);
    }
}
