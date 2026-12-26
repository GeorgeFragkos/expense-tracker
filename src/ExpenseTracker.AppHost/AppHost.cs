// Runs the app on a development PC. This project is never deployed.
var builder = DistributedApplication.CreateBuilder(args);

builder.AddDotnetProject("web", "../ExpenseTracker.Web/ExpenseTracker.Web.csproj");

builder.Build().Run();
