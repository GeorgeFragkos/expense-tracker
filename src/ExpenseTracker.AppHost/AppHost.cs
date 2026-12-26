// Runs the app on a development PC. This project is never deployed.
var builder = DistributedApplication.CreateBuilder(args);

// Git ignores this folder, so the local database is never published.
var storage = Path.GetFullPath("../../data", builder.AppHostDirectory);

// Kept in .NET user secrets. The README shows how to set it.
var setupCode = builder.AddParameter("setup-code", secret: true);

builder.AddDotnetProject("web", "../ExpenseTracker.Web/ExpenseTracker.Web.csproj")
    .WithEnvironment("Storage__Path", storage)
    .WithEnvironment("Setup__Code", setupCode);

builder.Build().Run();
