using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Web.Data;

/// <summary>Prepares the database when the app starts.</summary>
public static class DatabaseStartup
{
    /// <summary>Creates or updates the database. Safe here because only one copy of the app runs.</summary>
    public static async Task RunAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var paths = scope.ServiceProvider.GetRequiredService<StoragePaths>();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>().Database;

        Directory.CreateDirectory(paths.Folder);

        if (File.Exists(paths.DatabaseFile) && (await database.GetPendingMigrationsAsync(cancellationToken)).Any())
        {
            Copy(paths.DatabaseFile, paths.BeforeUpdateCopy);
        }

        await database.MigrateAsync(cancellationToken);

        // EF Core turns on WAL for new databases. WAL does not work on network drives, which Azure uses.
        await database.ExecuteSqlRawAsync("PRAGMA journal_mode=DELETE", cancellationToken);
    }

    /// <summary>Copies a database safely, even while the app is using it.</summary>
    internal static void Copy(string from, string to)
    {
        // Without pooling, both files are closed again as soon as the copy is done.
        using var source = new SqliteConnection($"Data Source={from};Pooling=False");
        using var target = new SqliteConnection($"Data Source={to};Pooling=False");
        source.Open();
        target.Open();
        source.BackupDatabase(target);
    }
}
