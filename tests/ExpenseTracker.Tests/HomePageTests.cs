using System.Net;

namespace ExpenseTracker.Tests;

public sealed class HomePageTests(AppFactory factory) : IClassFixture<AppFactory>
{
    [Fact]
    public async Task Home_page_is_served()
    {
        using var response = await factory.CreateHttpsClient().GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
