namespace ExpenseTracker.Web.Data;

/// <summary>Where the app keeps its files.</summary>
public sealed record StoragePaths(string Folder)
{
    /// <summary>The database file.</summary>
    public string DatabaseFile => Path.Combine(Folder, "app.db");

    /// <summary>A copy made just before an update changes the database.</summary>
    public string BeforeUpdateCopy => Path.Combine(Folder, "app.before-update.db");

    /// <summary>Chooses the folder from the app's settings.</summary>
    public static StoragePaths From(IConfiguration configuration)
    {
        if (configuration["Storage:Path"] is { Length: > 0 } folder)
        {
            return new StoragePaths(folder);
        }

        // On Azure, only the home folder survives restarts and updates.
        if (configuration["WEBSITE_SITE_NAME"] is { Length: > 0 } && configuration["HOME"] is { Length: > 0 } home)
        {
            return new StoragePaths(Path.Combine(home, "data", "expense-tracker"));
        }

        throw new InvalidOperationException(
            "Set Storage:Path to the folder for the database. Aspire does this for you: run the AppHost project.");
    }
}
