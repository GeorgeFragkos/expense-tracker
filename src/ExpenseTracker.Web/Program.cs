using ExpenseTracker.Web.Components;
using ExpenseTracker.Web.Data;
using ExpenseTracker.Web.Features.Auth;
using ExpenseTracker.Web.Features.Capture;
using ExpenseTracker.Web.Features.Categories;
using ExpenseTracker.Web.Features.Duplicates;
using ExpenseTracker.Web.Features.Export;
using ExpenseTracker.Web.Features.Payments;
using ExpenseTracker.Web.Features.Recurring;
using ExpenseTracker.Web.Features.Settings;
using ExpenseTracker.Web.Features.Summary;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(services => StoragePaths.From(services.GetRequiredService<IConfiguration>()));
builder.Services.AddDbContext<AppDbContext>((services, options) =>
    options.UseSqlite($"Data Source={services.GetRequiredService<StoragePaths>().DatabaseFile}"));
builder.Services.AddScoped<OwnerClock>();
builder.Services.AddScoped<MerchantRules>();
builder.Services.AddScoped<RecurringCatchUp>();
builder.Services.AddOwnerSignIn(builder.Configuration);
builder.Services.AddValidation();
builder.Services.AddProblemDetails();
builder.Services.AddRazorComponents()
    .AddInteractiveWebAssemblyComponents();

var app = builder.Build();

await DatabaseStartup.RunAsync(app.Services);

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// All data is under /api, which needs the owner unless an endpoint says otherwise. The pages hold no data.
var api = app.MapGroup("/api")
    .RequireAuthorization()
    .WithMetadata(new SkipStatusCodePagesAttribute());
api.MapAuth();
api.MapCapture();
api.MapCaptureKey();
api.MapListPayments();
api.MapEditPayments();
api.MapCategories();
api.MapSummary();
api.MapRecurring();
api.MapDuplicates();
api.MapExport();
api.MapSettings();

app.MapDefaultEndpoints();
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(ExpenseTracker.Web.Client._Imports).Assembly);

app.Run();
