using Microsoft.AspNetCore.Components.Server.Circuits;

namespace JapanManager.Web.Services;

// Updates the rates each time a browser tab opens the app or reconnects to it.
public class ExchangeRateUpdater(
    IServiceScopeFactory scopeFactory,
    IHostApplicationLifetime lifetime,
    ILogger<ExchangeRateUpdater> logger) : CircuitHandler
{
    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        // Not awaited, because the page must not wait for the fetch.
        _ = Task.Run(() => UpdateAsync(lifetime.ApplicationStopping), CancellationToken.None);
        return Task.CompletedTask;
    }

    private async Task UpdateAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ExchangeRateService>().UpdateAsync(cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Couldn't update the exchange rates.");
        }
    }
}
