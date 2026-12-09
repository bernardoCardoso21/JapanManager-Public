using System.Net;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace JapanManager.Tests;

public static class TestServices
{
    // Without a handler, every rate fetch fails.
    public static ExpenseService CreateExpenseService(
        TestDatabase database,
        TimeProvider timeProvider,
        HttpMessageHandler? handler = null)
    {
        var settingsService = new SettingsService(database);
        return new ExpenseService(
            database,
            settingsService,
            CreateExchangeRateService(database, timeProvider, handler),
            new UserClock(timeProvider, settingsService),
            timeProvider);
    }

    public static ExchangeRateService CreateExchangeRateService(
        TestDatabase database,
        TimeProvider timeProvider,
        HttpMessageHandler? handler = null) =>
        new(
            database,
            new SettingsService(database),
            new FrankfurterClient(
                new HttpClient(handler ?? StubHttpMessageHandler.Returning("", HttpStatusCode.BadGateway))
                {
                    BaseAddress = new Uri("https://rates.test/"),
                },
                NullLogger<FrankfurterClient>.Instance),
            timeProvider);

    public static string RateBody(DateOnly date, string rate) =>
        $$"""[{"date":"{{date:yyyy-MM-dd}}","base":"EUR","quote":"JPY","rate":{{rate}}}]""";
}
