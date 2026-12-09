using JapanManager.Web.Components;
using JapanManager.Web.Data;
using JapanManager.Web.Features.Budget;
using JapanManager.Web.Features.Dashboard;
using JapanManager.Web.Features.Documents;
using JapanManager.Web.Features.Auth;
using JapanManager.Web.Features.Export;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Features.Savings;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Features.Study;
using JapanManager.Web.Features.Tasks;
using JapanManager.Web.Features.WorkHours;
using JapanManager.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.DataProtection;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddAppDatabase(builder.Configuration, builder.Environment.ContentRootPath);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<UserClock>();
builder.Services.AddScoped<TaskService>();
builder.Services.AddScoped<TaskSectionService>();
builder.Services.AddScoped<CategoryService>();
builder.Services.AddScoped<ExpenseService>();
builder.Services.AddScoped<RecurringExpenseService>();
builder.Services.AddScoped<BudgetService>();
builder.Services.AddScoped<DailyService>();
builder.Services.AddScoped<DocumentService>();
builder.Services.AddScoped<StudyService>();
builder.Services.AddScoped<StudyActivityService>();
builder.Services.AddScoped<JobService>();
builder.Services.AddScoped<ShiftService>();
builder.Services.AddScoped<BreakPeriodService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<SavingsService>();
builder.Services.AddScoped<RunwayService>();
builder.Services.AddScoped<SeedImporter>();
builder.Services.AddScoped<ExportService>();
builder.Services.AddScoped<ExchangeRateService>();
builder.Services.AddHttpClient<FrankfurterClient>(client =>
{
    client.BaseAddress = new Uri("https://api.frankfurter.dev/");
    client.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddSingleton<CircuitHandler, ExchangeRateUpdater>();

builder.Services.AddAppIdentity();
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// Kept on the persistent volume, otherwise every new container would sign the user out.
builder.Services.AddDataProtection()
    .SetApplicationName("JapanManager")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.GetFullPath(
        builder.Configuration["DataProtection:KeysPath"] ?? "App_Data/keys",
        builder.Environment.ContentRootPath)));

builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

builder.Services.Configure<BackupOptions>(builder.Configuration.GetSection("Backup"));
builder.Services.PostConfigure<BackupOptions>(options =>
    options.Path = Path.GetFullPath(options.Path, builder.Environment.ContentRootPath));
builder.Services.AddSingleton<DatabaseBackup>();
builder.Services.AddHostedService<BackupWorker>();

var app = builder.Build();

if (AppCommands.Find(args) is { } command)
{
    Environment.ExitCode = await command(app);
    return;
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets().AllowAnonymous();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapAuthEndpoints();
app.MapExportEndpoints();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();