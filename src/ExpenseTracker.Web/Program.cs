using ExpenseTracker.Web.Components;
using ExpenseTracker.Web.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(services => StoragePaths.From(services.GetRequiredService<IConfiguration>()));
builder.Services.AddDbContext<AppDbContext>((services, options) =>
    options.UseSqlite($"Data Source={services.GetRequiredService<StoragePaths>().DatabaseFile}"));
builder.Services.AddScoped<OwnerClock>();
builder.Services.AddRazorComponents()
    .AddInteractiveWebAssemblyComponents();

var app = builder.Build();

await DatabaseStartup.RunAsync(app.Services);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.MapDefaultEndpoints();
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(ExpenseTracker.Web.Client._Imports).Assembly);

app.Run();
