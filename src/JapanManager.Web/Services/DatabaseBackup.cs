using System.Globalization;
using JapanManager.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace JapanManager.Web.Services;

// VACUUM INTO writes a consistent copy even while the app writes; copying the file of a running database may not.
public class DatabaseBackup(
    IDbContextFactory<AppDbContext> contextFactory,
    IOptions<BackupOptions> options,
    TimeProvider timeProvider)
{
    private const string DailyPrefix = "japanmanager-";

    public async Task<string> CreateAsync(string fileName, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(options.Value.Path);
        var target = Path.Combine(options.Value.Path, fileName);

        // Renamed only once VACUUM INTO succeeds, so a copy cut short by a full disk or a killed container never counts as a backup.
        var partial = target + ".partial";
        File.Delete(partial);
        try
        {
            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
            await context.Database.ExecuteSqlRawAsync("VACUUM INTO {0}", [partial], cancellationToken);
        }
        catch
        {
            File.Delete(partial);
            throw;
        }

        File.Move(partial, target);
        return target;
    }

    public Task<string> CreateBeforeMigrationAsync(CancellationToken cancellationToken) =>
        CreateAsync(
            string.Create(CultureInfo.InvariantCulture, $"pre-migrate-{timeProvider.GetUtcNow():yyyyMMdd-HHmmss}.db"),
            cancellationToken);

    public async Task<string?> CreateDailyAsync(CancellationToken cancellationToken)
    {
        var fileName = string.Create(CultureInfo.InvariantCulture, $"{DailyPrefix}{timeProvider.GetUtcNow():yyyyMMdd}.db");
        if (File.Exists(Path.Combine(options.Value.Path, fileName)))
        {
            return null;
        }

        var path = await CreateAsync(fileName, cancellationToken);
        DeleteOldDailyBackups();
        return path;
    }

    private void DeleteOldDailyBackups()
    {
        var old = Directory.GetFiles(options.Value.Path, $"{DailyPrefix}????????.db")
            .OrderDescending(StringComparer.Ordinal)
            .Skip(options.Value.Keep);

        foreach (var file in old)
        {
            File.Delete(file);
        }
    }
}
