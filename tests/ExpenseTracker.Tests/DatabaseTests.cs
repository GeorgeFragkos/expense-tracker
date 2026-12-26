extern alias web;

using ExpenseTracker.Web.Client.Contracts;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using web::ExpenseTracker.Web.Data;

namespace ExpenseTracker.Tests;

public sealed class DatabaseTests : IAsyncLifetime
{
    private readonly AppFactory _app = new();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task Journal_mode_is_delete()
    {
        await AddPaymentAsync(_app);

        Assert.Equal("delete", await ReadTextAsync(DatabaseFile(_app), "PRAGMA journal_mode"));
    }

    [Fact]
    public async Task Starting_categories_exist()
    {
        var categories = await _app.WithDbAsync(db => db.Categories.OrderBy(c => c.Id).ToListAsync(Token));

        Assert.Equal(
            ["Groceries", "Eating out", "Transport", "Home", "Bills", "Health", "Shopping", "Fun", "Other"],
            categories.Select(c => c.Name));
        Assert.Equal("Other", Assert.Single(categories, c => c.IsFallback).Name);
    }

    [Fact]
    public async Task Data_survives_restart()
    {
        var saved = await AddPaymentAsync(_app);

        await using var restarted = Restart();
        var payment = await restarted.WithDbAsync(db => db.Payments.SingleAsync(Token));

        Assert.Equal(saved, payment.Id);
        Assert.Equal(1250, payment.AmountCents);
        Assert.Equal(new DateOnly(2026, 12, 26), payment.Date);
        Assert.Equal(PaymentSource.Manual, payment.Source);
    }

    [Fact]
    public async Task Exact_times_are_read_back_as_utc()
    {
        await AddPaymentAsync(_app);

        var payment = await _app.WithDbAsync(db => db.Payments.AsNoTracking().SingleAsync(Token));

        Assert.Equal(DateTimeKind.Utc, payment.CreatedUtc.Kind);
        Assert.Equal(_app.Clock.GetUtcNow().UtcDateTime, payment.CreatedUtc);
    }

    [Fact]
    public async Task Same_shortcut_message_cannot_be_stored_twice()
    {
        await AddPaymentAsync(_app, "same-message");

        await Assert.ThrowsAsync<DbUpdateException>(() => AddPaymentAsync(_app, "same-message"));
    }

    [Theory]
    [InlineData("Europe/Athens", "2026-12-27")]
    [InlineData("UTC", "2026-12-26")]
    public async Task Today_uses_owner_time_zone(string timeZone, string expected)
    {
        await _app.WithDbAsync(db => db.Settings.ExecuteUpdateAsync(s => s.SetProperty(x => x.TimeZoneId, timeZone), Token));
        _app.Clock.SetUtcNow(new DateTimeOffset(2026, 12, 26, 23, 30, 0, TimeSpan.Zero));

        await using var scope = _app.Services.CreateAsyncScope();
        var today = await scope.ServiceProvider.GetRequiredService<OwnerClock>().TodayAsync(Token);

        Assert.Equal(DateOnly.Parse(expected), today);
    }

    [Fact]
    public async Task Existing_data_is_copied_before_an_update()
    {
        // An older database that has none of this version's tables yet.
        await RunAsync(DatabaseFile(_app), "CREATE TABLE Old (Text TEXT); INSERT INTO Old VALUES ('kept')");

        _ = _app.Services;

        var copy = Path.Combine(_app.Folder, "app.before-update.db");
        Assert.Equal("kept", await ReadTextAsync(copy, "SELECT Text FROM Old"));
        Assert.Equal("0", await ReadTextAsync(copy, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'Payments'"));
        Assert.Equal("1", await ReadTextAsync(DatabaseFile(_app), "SELECT COUNT(*) FROM sqlite_master WHERE name = 'Payments'"));
    }

    [Fact]
    public async Task Restart_without_an_update_makes_no_copy()
    {
        await AddPaymentAsync(_app);

        await using var restarted = Restart();
        _ = restarted.Services;

        Assert.False(File.Exists(Path.Combine(_app.Folder, "app.before-update.db")));
    }

    [Fact]
    public void Azure_uses_the_folder_that_survives_updates()
    {
        var home = Path.GetTempPath();

        var paths = StoragePaths.From(Settings(("WEBSITE_SITE_NAME", "test-site"), ("HOME", home)));

        Assert.Equal(Path.Combine(home, "data", "expense-tracker", "app.db"), paths.DatabaseFile);
    }

    [Fact]
    public void Missing_storage_setting_is_explained()
    {
        var error = Assert.Throws<InvalidOperationException>(() => StoragePaths.From(Settings()));

        Assert.Contains("Storage:Path", error.Message);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string DatabaseFile(AppFactory app) => Path.Combine(app.Folder, "app.db");

    private static IConfiguration Settings(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => KeyValuePair.Create<string, string?>(v.Key, v.Value)))
            .Build();

    private static Task<Guid> AddPaymentAsync(AppFactory app, string? fingerprint = null) => app.WithDbAsync(async db =>
    {
        var now = app.Clock.GetUtcNow().UtcDateTime;
        var payment = new Payment
        {
            AmountCents = 1250,
            Merchant = "Test Bakery",
            CategoryId = 1,
            Date = DateOnly.FromDateTime(now),
            OccurredUtc = now,
            CreatedUtc = now,
            Source = PaymentSource.Manual,
            CaptureFingerprint = fingerprint
        };
        db.Payments.Add(payment);
        await db.SaveChangesAsync(Token);
        return payment.Id;
    });

    /// <summary>Starts a second app on the first one's folder. The first one still cleans the folder up.</summary>
    private AppFactory Restart()
    {
        SqliteConnection.ClearAllPools();
        return new AppFactory { Folder = _app.Folder, KeepFolder = true };
    }

    private static async Task RunAsync(string file, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={file};Pooling=False");
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(Token);
    }

    private static async Task<string?> ReadTextAsync(string file, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={file};Pooling=False");
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (await command.ExecuteScalarAsync(Token))?.ToString();
    }
}
