using JapanManager.Web.Data;
using JapanManager.Web.Features.Auth;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Services;

public static class AppCommands
{
    private static readonly Dictionary<string, Func<WebApplication, Task<int>>> Commands = new()
    {
        ["seed"] = SeedAsync,
        ["migrate"] = app => MigrateAsync(app.Services, CancellationToken.None),
        ["create-account"] = app => AccountCommands.CreateAccountAsync(app.Services, CancellationToken.None),
        ["reset-password"] = app => AccountCommands.ResetPasswordAsync(app.Services, CancellationToken.None),
    };

    // Other arguments, such as urls=http://0.0.0.0:8080, are configuration and start the web server.
    public static Func<WebApplication, Task<int>>? Find(string[] args) =>
        args is [var name] && Commands.TryGetValue(name, out var command) ? command : null;

    private static async Task<int> SeedAsync(WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
        {
            Console.Error.WriteLine("The seed command is only available in Development.");
            return 1;
        }

        var path = Path.GetFullPath(
            app.Configuration["Seed:Path"] ?? throw new InvalidOperationException("'Seed:Path' is not configured."),
            app.Environment.ContentRootPath);

        await using var scope = app.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<SeedImporter>()
            .ImportAsync(path, CancellationToken.None);

        foreach (var error in result.Errors)
        {
            Console.Error.WriteLine(error);
        }

        Console.WriteLine(
            $"Imported {result.Sections} task sections, {result.Tasks} tasks, "
            + $"{result.Categories} categories, {result.Expenses} expenses, "
            + $"{result.MonthlyBudgets} monthly budgets, {result.Accounts} accounts, "
            + $"{result.Goals} savings goals, {result.Documents} documents and {result.StudyActivities} study activities from {path}.");
        return result.Errors.Count == 0 ? 0 : 1;
    }

    // Backs up first, so a failed migration can be undone by restoring the copy.
    private static async Task<int> MigrateAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var context = await services.GetRequiredService<IDbContextFactory<AppDbContext>>()
            .CreateDbContextAsync(cancellationToken);
        var pending = (await context.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        if (pending.Count == 0)
        {
            Console.WriteLine("The database is up to date.");
            return 0;
        }

        if ((await context.Database.GetAppliedMigrationsAsync(cancellationToken)).Any())
        {
            var backup = await services.GetRequiredService<DatabaseBackup>().CreateBeforeMigrationAsync(cancellationToken);
            Console.WriteLine($"Backed up the database to {backup}.");
        }

        await context.Database.MigrateAsync(cancellationToken);
        Console.WriteLine($"Applied {string.Join(", ", pending)}.");
        return 0;
    }
}
