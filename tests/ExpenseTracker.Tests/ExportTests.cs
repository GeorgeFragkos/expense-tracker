extern alias web;

using System.Net;
using System.Text;
using ExpenseTracker.Web.Client;
using ExpenseTracker.Web.Client.Contracts;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using web::ExpenseTracker.Web.Data;

namespace ExpenseTracker.Tests;

public sealed class ExportTests : IAsyncLifetime
{
    private readonly AppFactory _app = new();
    private HttpClient _owner = null!;
    private ApiClient _api = null!;

    public async ValueTask InitializeAsync()
    {
        _owner = await _app.CreateOwnerClientAsync();
        _api = new ApiClient(_owner);
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Theory]
    [InlineData("GET", "/api/export/csv")]
    [InlineData("GET", "/api/export/database")]
    [InlineData("POST", "/api/export/database/saved")]
    [InlineData("GET", "/api/settings")]
    [InlineData("PUT", "/api/settings/time-zone")]
    public async Task Downloads_and_settings_require_sign_in(string method, string url)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), url);
        using var response = await _app.CreateHttpsClient().SendAsync(request, Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Csv_keeps_separators_quotes_lines_and_Greek_text()
    {
        await AddAsync(New("Φούρνος; \"Δοκιμή\", 1", cents: 123456, note: "Line one\nLine two", paidWith: "Test Card"));

        var file = await _api.DownloadPaymentsAsync();

        Assert.Equal(("expenses-2026-12-26.csv", "text/csv"), (file.Name, file.Type));
        Assert.Equal(Encoding.UTF8.GetPreamble(), file.Content[..3]);
        Assert.Equal(
            "Date;Merchant;Amount;Category;Paid with;Source;Note\r\n"
            + "2026-12-20;\"Φούρνος; \"\"Δοκιμή\"\", 1\";1234,56;Groceries;Test Card;Manual;\"Line one\nLine two\"\r\n",
            Text(file));
    }

    [Theory]
    [InlineData("=1+1")]
    [InlineData("+1")]
    [InlineData("-1")]
    [InlineData("@SUM(A1)")]
    [InlineData("\t=1+1")]
    public async Task Csv_text_cannot_run_as_a_formula(string text)
    {
        await AddAsync(New(text, note: text, paidWith: text));

        Assert.Equal(
            $"2026-12-20;'{text};5,00;Groceries;'{text};Manual;'{text}",
            Text(await _api.DownloadPaymentsAsync()).Split("\r\n")[1]);
    }

    [Fact]
    public async Task Csv_lists_every_existing_payment_newest_first()
    {
        var deleted = New("Deleted", "2026-12-22");
        deleted.DeletedUtc = deleted.CreatedUtc;
        await AddAsync(New("Old", "2020-01-02"), New(null, "2026-12-24", cents: null), New("New", "2026-12-25"), deleted);

        Assert.Equal(
            ["2026-12-25;New;5,00", "2026-12-24;;", "2020-01-02;Old;5,00"],
            Text(await _api.DownloadPaymentsAsync()).Split("\r\n")[1..^1].Select(l => string.Join(';', l.Split(';')[..3])));
    }

    [Fact]
    public async Task Database_copy_opens_and_has_the_same_payments()
    {
        await AddAsync(New("One"), New("Two"));

        var file = await _api.DownloadDatabaseAsync();

        Assert.Equal("expense-tracker-backup-2026-12-26.db", file.Name);
        var path = Path.Combine(_app.Folder, "downloaded.db");
        await File.WriteAllBytesAsync(path, file.Content, Token);
        await using var copy = new SqliteConnection($"Data Source={path};Pooling=False");
        await copy.OpenAsync(Token);
        Assert.Equal("ok", Ask("PRAGMA integrity_check"));
        Assert.Equal("delete", Ask("PRAGMA journal_mode"));
        Assert.Equal("One,Two", Ask("SELECT group_concat(Merchant, ',') FROM (SELECT Merchant FROM Payments ORDER BY Merchant)"));

        object? Ask(string sql)
        {
            using var command = copy.CreateCommand();
            command.CommandText = sql;
            return command.ExecuteScalar();
        }
    }

    [Fact]
    public async Task Restored_copy_brings_back_the_payments_and_the_login()
    {
        await AddAsync(New("Before backup"));
        var file = await _api.DownloadDatabaseAsync();
        await AddAsync(New("After backup"));

        // The same steps as in docs/hosting.md, in a new app.
        var folder = Directory.CreateTempSubdirectory("expense-tracker-").FullName;
        await File.WriteAllBytesAsync(Path.Combine(folder, "app.db"), file.Content, Token);
        await using var restored = new AppFactory { Folder = folder };
        var api = new ApiClient(restored.CreateHttpsClient());
        await api.LoginAsync(new LoginRequest(AppFactory.OwnerEmail, AppFactory.OwnerPassword));

        Assert.Equal(["Before backup"], (await api.GetPaymentsAsync(0, 10)).Items.Select(p => p.Merchant));
    }

    [Theory]
    [InlineData("/api/export/csv")]
    [InlineData("/api/export/database")]
    public async Task Downloads_are_not_kept_by_the_browser(string url)
    {
        using var response = await _owner.GetAsync(url, Token);

        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Backup_is_due_after_30_days()
    {
        Assert.False(await IsDueAsync());

        // Counting starts when the first payment was added, not on its date.
        await AddAsync(New("Old purchase", "2020-01-02", added: _app.Clock.GetUtcNow().UtcDateTime));
        Assert.False(await IsDueAsync());

        await MoveAsync(30);
        Assert.False(await IsDueAsync());
        await MoveAsync(1);
        Assert.True(await IsDueAsync());

        // Only a saved copy counts.
        await _api.DownloadPaymentsAsync();
        await _api.DownloadDatabaseAsync();
        Assert.True(await IsDueAsync());
        await _api.ConfirmBackupAsync();
        Assert.False(await IsDueAsync());
        Assert.Equal(_app.Clock.GetUtcNow().UtcDateTime, (await _api.GetSettingsAsync()).LastBackupUtc);

        await MoveAsync(30);
        Assert.False(await IsDueAsync());
        await MoveAsync(1);
        Assert.True(await IsDueAsync());

        await _app.WithDbAsync(db => db.Payments.ExecuteDeleteAsync(Token));
        Assert.False(await IsDueAsync());
    }

    [Fact]
    public async Task Time_zone_can_be_changed()
    {
        Assert.Equal("Europe/Athens", (await _api.GetSettingsAsync()).TimeZoneId);

        await _api.SaveTimeZoneAsync("Pacific/Auckland");

        Assert.Equal("Pacific/Auckland", (await _api.GetSettingsAsync()).TimeZoneId);
        _app.Clock.SetUtcNow(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));
        Assert.Equal("2027-01", (await _api.GetSummaryAsync()).Month);
    }

    [Theory]
    [InlineData("Mars/Olympus")]
    [InlineData("")]
    public async Task Unknown_time_zone_is_rejected(string timeZone)
    {
        await Assert.ThrowsAsync<ApiException>(() => _api.SaveTimeZoneAsync(timeZone));

        Assert.Equal("Europe/Athens", (await _api.GetSettingsAsync()).TimeZoneId);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Text(DownloadedFile file) => Encoding.UTF8.GetString(file.Content[3..]);

    private async Task<bool> IsDueAsync() => (await _api.GetSummaryAsync()).BackupDue;

    /// <summary>Moves the clock and logs in again, because a login lasts 30 days.</summary>
    private async Task MoveAsync(int days)
    {
        _app.Clock.Advance(TimeSpan.FromDays(days));
        await _api.LoginAsync(new LoginRequest(AppFactory.OwnerEmail, AppFactory.OwnerPassword));
    }

    private static Payment New(
        string? merchant, string date = "2026-12-20", long? cents = 500, string? note = null, string? paidWith = null,
        DateTime? added = null)
    {
        var day = DateOnly.Parse(date);
        var time = day.ToDateTime(new TimeOnly(10, 0), DateTimeKind.Utc);
        return new Payment
        {
            AmountCents = cents, Merchant = merchant, CategoryId = 1, Date = day, OccurredUtc = time,
            CreatedUtc = added ?? time, Source = PaymentSource.Manual, Note = note, PaidWith = paidWith
        };
    }

    private Task AddAsync(params Payment[] payments) => _app.WithDbAsync(db =>
    {
        db.Payments.AddRange(payments);
        return db.SaveChangesAsync(Token);
    });
}
