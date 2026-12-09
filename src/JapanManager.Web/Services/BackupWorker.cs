using Microsoft.Extensions.Options;

namespace JapanManager.Web.Services;

// Checks hourly, so a day is still backed up when the PC was off at any fixed time.
public sealed class BackupWorker(
    DatabaseBackup backup,
    IOptions<BackupOptions> options,
    TimeProvider timeProvider,
    ILogger<BackupWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromHours(1), timeProvider);
        do
        {
            try
            {
                if (await backup.CreateDailyAsync(stoppingToken) is { } path)
                {
                    logger.LogInformation("Created daily backup {Path}", path);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Daily backup failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
