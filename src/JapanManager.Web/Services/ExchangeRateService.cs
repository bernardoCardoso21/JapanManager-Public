using JapanManager.Web.Data;
using JapanManager.Web.Features.Settings;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Services;

public enum RateSource
{
    Live,
    Planning,
}

// Date is the day the rate was published for. The planning rate has none.
public sealed record RateLookup(decimal EurJpy, RateSource Source, DateOnly? Date);

public class ExchangeRateService(
    IDbContextFactory<AppDbContext> contextFactory,
    SettingsService settingsService,
    FrankfurterClient client,
    TimeProvider timeProvider)
{
    public async Task<RateLookup> GetAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var settings = await settingsService.GetAsync(cancellationToken);
        if (settings.UseLiveRates)
        {
            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
            var stored = await context.ExchangeRates
                .AsNoTracking()
                .Where(rate => rate.Date <= date)
                .OrderByDescending(rate => rate.Date)
                .FirstOrDefaultAsync(cancellationToken);
            if (stored is not null)
            {
                return new RateLookup(stored.EurJpy, RateSource.Live, stored.Date);
            }
        }

        return new RateLookup(settings.PlanningRateEurJpy, RateSource.Planning, null);
    }

    // Like GetAsync, but first tries to fetch the rate of a past date that isn't stored.
    // A failed fetch isn't an error, because GetAsync always has a fallback.
    public async Task<RateLookup> GetOrFetchAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var settings = await settingsService.GetAsync(cancellationToken);
        var rate = await GetAsync(date, cancellationToken);
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        // ExchangeRateUpdater fetches today's rate, so paying today never waits for the network.
        if (!settings.UseLiveRates || rate.Date == date || date >= today)
        {
            return rate;
        }

        await FetchAsync(date, date, cancellationToken);
        return await GetAsync(date, cancellationToken);
    }

    public async Task<ExchangeRate?> GetLatestAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.ExchangeRates
            .AsNoTracking()
            .OrderByDescending(rate => rate.Date)
            .FirstOrDefaultAsync(cancellationToken);
    }

    // Returns false if no rates could be fetched. Stored rates are left alone then.
    public async Task<bool> FetchAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var rates = await client.GetRatesAsync(from, to, cancellationToken);
        if (rates.Count == 0)
        {
            return false;
        }

        var fetchedAt = timeProvider.GetUtcNow();
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        foreach (var rate in rates)
        {
            // A single statement, so that two fetches at the same time can't conflict on the date.
            await context.Database.ExecuteSqlAsync(
                $"""
                 INSERT INTO "ExchangeRates" ("Date", "EurJpy", "FetchedAt")
                 VALUES ({rate.Date}, {rate.EurJpy}, {fetchedAt})
                 ON CONFLICT ("Date") DO UPDATE SET "EurJpy" = excluded."EurJpy", "FetchedAt" = excluded."FetchedAt"
                 """,
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    // Starts at the newest stored rate, to fill in the days when the app wasn't running.
    public async Task<bool> UpdateAsync(CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var latest = await GetLatestAsync(cancellationToken);
        return await FetchAsync(latest?.Date ?? today, today, cancellationToken);
    }
}
