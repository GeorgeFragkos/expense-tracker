extern alias web;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using web::ExpenseTracker.Web.Data;

namespace ExpenseTracker.Tests;

/// <summary>Runs the whole app in memory, with its own database folder and a clock the tests control.</summary>
public sealed class AppFactory : WebApplicationFactory<web::Program>
{
    /// <summary>The app's clock. It moves only when a test moves it.</summary>
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero));

    /// <summary>The app's storage folder. Give two factories the same folder to test a restart.</summary>
    public string Folder
    {
        get => field ??= Directory.CreateTempSubdirectory("expense-tracker-").FullName;
        init;
    }

    /// <summary>Keeps the folder after this app stops, so the next one can open it.</summary>
    public bool KeepFolder { get; init; }

    /// <summary>Creates a client that uses HTTPS, as real visitors do.</summary>
    public HttpClient CreateHttpsClient() =>
        CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    /// <summary>Runs code against the app's database.</summary>
    public async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Storage:Path", Folder);
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        // Pooled connections keep the file open, which blocks deleting it on Windows.
        SqliteConnection.ClearAllPools();
        if (!KeepFolder && Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }
    }
}
