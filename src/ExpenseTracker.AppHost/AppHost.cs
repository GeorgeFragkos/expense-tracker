// Runs the app on a development PC. This project is never deployed.
var builder = DistributedApplication.CreateBuilder(args);

// Git ignores this folder, so the local database is never published.
var storage = Path.GetFullPath("../../data", builder.AppHostDirectory);

builder.AddDotnetProject("web", "../ExpenseTracker.Web/ExpenseTracker.Web.csproj")
    .WithEnvironment("Storage__Path", storage);

builder.Build().Run();
