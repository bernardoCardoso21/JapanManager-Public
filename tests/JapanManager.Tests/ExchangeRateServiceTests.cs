using System.Net;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Tests;

public sealed class ExchangeRateServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Friday = new(2026, 12, 4);
    private static readonly DateOnly Monday = new(2026, 12, 7);

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task GetAsync_ExactDate_ReturnsStoredRate()
    {
        await StoreAsync((Friday, 174.1m), (Monday, 174.31m));

        Assert.Equal(new RateLookup(174.1m, RateSource.Live, Friday), await GetAsync(Friday));
    }

    [Fact]
    public async Task GetAsync_Weekend_ReturnsLatestEarlierRateWithItsDate()
    {
        await StoreAsync((new DateOnly(2026, 12, 3), 173m), (Friday, 174.1m), (Monday, 174.31m));

        Assert.Equal(new RateLookup(174.1m, RateSource.Live, Friday), await GetAsync(Friday.AddDays(2)));
    }

    [Fact]
    public async Task GetAsync_BeforeFirstStoredRate_ReturnsPlanningRate()
    {
        await StoreAsync((Friday, 174.1m));

        Assert.Equal(new RateLookup(185m, RateSource.Planning, null), await GetAsync(Friday.AddDays(-1)));
    }

    [Fact]
    public async Task GetAsync_LiveRatesOff_ReturnsPlanningRate()
    {
        await StoreAsync((Friday, 174.1m));
        var settingsService = new SettingsService(_database);
        var settings = await settingsService.GetAsync(CancellationToken.None);
        settings.UseLiveRates = false;
        settings.PlanningRateEurJpy = 180.5m;
        await settingsService.SaveAsync(settings, CancellationToken.None);

        Assert.Equal(new RateLookup(180.5m, RateSource.Planning, null), await GetAsync(Friday));
    }

    [Fact]
    public async Task GetOrFetchAsync_PastDateWithoutRate_FetchesAndStoresIt()
    {
        var september = new DateOnly(2026, 9, 1);
        await StoreAsync((Monday, 174.31m));
        var handler = StubHttpMessageHandler.Returning(TestServices.RateBody(september, "171.5"));

        var rate = await CreateService(handler).GetOrFetchAsync(september, CancellationToken.None);

        Assert.Equal(new RateLookup(171.5m, RateSource.Live, september), rate);
        Assert.Equal(2, (await StoredAsync()).Count);
    }

    [Fact]
    public async Task GetOrFetchAsync_FetchFails_UsesLatestEarlierRate()
    {
        await StoreAsync((Friday, 174.1m));
        var handler = StubHttpMessageHandler.Returning("", HttpStatusCode.BadGateway);

        var rate = await CreateService(handler).GetOrFetchAsync(Monday, CancellationToken.None);

        Assert.Equal(new RateLookup(174.1m, RateSource.Live, Friday), rate);
        Assert.Single(handler.Requests);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(-1, true)]
    [InlineData(-30, false)]
    public async Task GetOrFetchAsync_NoFetchNeeded_SendsNoRequest(int days, bool useLiveRates)
    {
        await StoreAsync((Monday, 174.31m));
        var settingsService = new SettingsService(_database);
        var settings = await settingsService.GetAsync(CancellationToken.None);
        settings.UseLiveRates = useLiveRates;
        await settingsService.SaveAsync(settings, CancellationToken.None);
        var handler = StubHttpMessageHandler.Returning("[]");

        var rate = await CreateService(handler)
            .GetOrFetchAsync(new DateOnly(2026, 12, 8).AddDays(days), CancellationToken.None);

        Assert.Equal(useLiveRates ? 174.31m : 185m, rate.EurJpy);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task GetLatestAsync_SeveralRates_ReturnsNewestByDate()
    {
        var service = CreateService(StubHttpMessageHandler.Returning("[]"));
        Assert.Null(await service.GetLatestAsync(CancellationToken.None));

        await StoreAsync((Monday, 174.31m), (Friday, 174.1m));

        Assert.Equal(Monday, (await service.GetLatestAsync(CancellationToken.None))?.Date);
    }

    [Fact]
    public async Task FetchAsync_Weekend_StoresRateUnderPublishedDate()
    {
        var sunday = Friday.AddDays(2);

        Assert.True(await CreateService(StubHttpMessageHandler.Returning(TestServices.RateBody(Friday, "174.1")))
            .FetchAsync(sunday, sunday, CancellationToken.None));

        var rate = Assert.Single(await StoredAsync());
        Assert.Equal(Friday, rate.Date);
        Assert.Equal(174.1m, rate.EurJpy);
        Assert.Equal(Now, rate.FetchedAt);
    }

    [Fact]
    public async Task FetchAsync_SameDateTwice_KeepsOneRowWithNewestRate()
    {
        await CreateService(StubHttpMessageHandler.Returning(TestServices.RateBody(Monday, "174.31")))
            .FetchAsync(Monday, Monday, CancellationToken.None);
        await CreateService(StubHttpMessageHandler.Returning(TestServices.RateBody(Monday, "174.35")))
            .FetchAsync(Monday, Monday, CancellationToken.None);

        Assert.Equal(174.35m, Assert.Single(await StoredAsync()).EurJpy);
        Assert.Equal(new RateLookup(174.35m, RateSource.Live, Monday), await GetAsync(Monday));
    }

    [Fact]
    public async Task FetchAsync_Failure_ReturnsFalseAndKeepsStoredRates()
    {
        await StoreAsync((Friday, 174.1m));

        Assert.False(await CreateService(StubHttpMessageHandler.Returning("", HttpStatusCode.BadGateway))
            .FetchAsync(Friday, Monday, CancellationToken.None));

        Assert.Equal(174.1m, Assert.Single(await StoredAsync()).EurJpy);
    }

    [Fact]
    public async Task UpdateAsync_NoStoredRates_RequestsToday()
    {
        var handler = StubHttpMessageHandler.Returning(TestServices.RateBody(Monday, "174.31"));

        Assert.True(await CreateService(handler).UpdateAsync(CancellationToken.None));

        Assert.EndsWith("&from=2026-12-08&to=2026-12-08", Assert.Single(handler.Requests)?.AbsoluteUri);
    }

    [Fact]
    public async Task UpdateAsync_StoredRates_RequestsFromNewestToToday()
    {
        await StoreAsync((new DateOnly(2026, 11, 20), 173m), (new DateOnly(2026, 11, 27), 173.5m));
        var handler = StubHttpMessageHandler.Returning(TestServices.RateBody(Monday, "174.31"));

        await CreateService(handler).UpdateAsync(CancellationToken.None);

        Assert.EndsWith("&from=2026-11-27&to=2026-12-08", Assert.Single(handler.Requests)?.AbsoluteUri);
    }

    private Task<RateLookup> GetAsync(DateOnly date) =>
        CreateService(StubHttpMessageHandler.Returning("[]")).GetAsync(date, CancellationToken.None);

    private ExchangeRateService CreateService(HttpMessageHandler handler) =>
        TestServices.CreateExchangeRateService(_database, new FixedTimeProvider(Now), handler);

    private async Task StoreAsync(params (DateOnly Date, decimal EurJpy)[] rates)
    {
        await using var context = _database.CreateDbContext();
        context.ExchangeRates.AddRange(
            rates.Select(rate => new ExchangeRate { Date = rate.Date, EurJpy = rate.EurJpy, FetchedAt = Now }));
        await context.SaveChangesAsync();
    }

    private async Task<List<ExchangeRate>> StoredAsync()
    {
        await using var context = _database.CreateDbContext();
        return await context.ExchangeRates.AsNoTracking().ToListAsync();
    }
}
