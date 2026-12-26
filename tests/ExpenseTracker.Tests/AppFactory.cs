extern alias web;

using System.Net.Http.Json;
using ExpenseTracker.Web.Client.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using web::ExpenseTracker.Web.Data;

namespace ExpenseTracker.Tests;

/// <summary>Runs the whole app in memory, with its own database folder and a clock the tests control.</summary>
public sealed class AppFactory : WebApplicationFactory<web::Program>
{
    /// <summary>Made-up values, used only by tests.</summary>
    public const string SetupCode = "test-setup-code", OwnerEmail = "owner@example.com", OwnerPassword = "test password 123";

    /// <summary>A valid first-time setup.</summary>
    public static readonly SetupRequest ValidSetup = new(SetupCode, OwnerEmail, OwnerPassword, "Europe/Athens");

    /// <summary>The app's clock. It moves only when a test moves it.</summary>
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero));

    /// <summary>Everything the app has logged.</summary>
    public LogRecorder Logs { get; } = new();

    /// <summary>The app's storage folder. Give two factories the same folder to test a restart.</summary>
    public string Folder
    {
        get => field ??= Directory.CreateTempSubdirectory("expense-tracker-").FullName;
        init;
    }

    /// <summary>Keeps the folder after this app stops, so the next one can open it.</summary>
    public bool KeepFolder { get; init; }

    /// <summary>Extra settings for this app. They win over the defaults.</summary>
    public Dictionary<string, string> Settings { get; init; } = [];

    /// <summary>Sets the app up and returns a client that is signed in as the owner.</summary>
    public async Task<HttpClient> CreateOwnerClientAsync()
    {
        var client = CreateHttpsClient();
        using var response = await client.PostAsJsonAsync("/api/auth/setup", ValidSetup);
        response.EnsureSuccessStatusCode();
        return client;
    }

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
        builder.UseSetting("Setup:Code", SetupCode);
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services => 
            services.AddSingleton<TimeProvider>(Clock).AddSingleton<ILoggerProvider>(Logs));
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
