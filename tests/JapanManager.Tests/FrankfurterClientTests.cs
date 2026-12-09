using System.Net;
using JapanManager.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace JapanManager.Tests;

public class FrankfurterClientTests
{
    private static readonly DateOnly From = new(2026, 12, 4);
    private static readonly DateOnly To = new(2026, 12, 7);

    [Fact]
    public async Task GetRatesAsync_ValidResponse_ReturnsPublishedDatesAndExactRates()
    {
        var handler = StubHttpMessageHandler.Returning(
            """
            [{"date":"2026-12-04","base":"EUR","quote":"JPY","rate":174.1},
             {"date":"2026-12-07","base":"EUR","quote":"JPY","rate":174.31}]
            """);

        var rates = await CreateClient(handler).GetRatesAsync(From, To, CancellationToken.None);

        Assert.Equal([new PublishedRate(From, 174.1m), new PublishedRate(To, 174.31m)], rates);
        Assert.Equal(
            "https://rates.test/v2/rates?base=EUR&quotes=JPY&providers=ecb&from=2026-12-04&to=2026-12-07",
            Assert.Single(handler.Requests)?.AbsoluteUri);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task GetRatesAsync_HttpError_ReturnsNoRates(HttpStatusCode status)
    {
        var client = CreateClient(StubHttpMessageHandler.Returning("""{"message":"error"}""", status));

        Assert.Empty(await client.GetRatesAsync(From, To, CancellationToken.None));
    }

    [Fact]
    public async Task GetRatesAsync_NoConnection_ReturnsNoRates()
    {
        var client = CreateClient(new StubHttpMessageHandler(
            (_, _) => throw new HttpRequestException("No such host is known.")));

        Assert.Empty(await client.GetRatesAsync(From, To, CancellationToken.None));
    }

    [Fact]
    public async Task GetRatesAsync_Timeout_ReturnsNoRates()
    {
        var client = CreateClient(NeverResponding(), TimeSpan.FromMilliseconds(50));

        Assert.Empty(await client.GetRatesAsync(From, To, CancellationToken.None));
    }

    [Fact]
    public async Task GetRatesAsync_CancelledByCaller_Throws()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateClient(NeverResponding()).GetRatesAsync(From, To, cancellation.Token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("[null]")]
    [InlineData("<html>Sign in to the Wi-Fi</html>")]
    [InlineData("""[{"date":"2026-12-07","base":"EUR","quote":"JPY","rate":174""")]
    [InlineData("""{"date":"2026-12-07","rate":174.31}""")]
    [InlineData("""[{"date":"2026-12-07","base":"EUR","quote":"JPY"}]""")]
    [InlineData("""[{"base":"EUR","quote":"JPY","rate":174.31}]""")]
    [InlineData("""[{"date":"2026-12-07","base":"EUR","quote":"JPY","rate":0}]""")]
    [InlineData("""[{"date":"2026-12-07","base":"EUR","quote":"JPY","rate":-174.31}]""")]
    [InlineData("""[{"date":"2026-12-07","base":"JPY","quote":"EUR","rate":0.0057}]""")]
    public async Task GetRatesAsync_InvalidBody_ReturnsNoRates(string body)
    {
        var client = CreateClient(StubHttpMessageHandler.Returning(body));

        Assert.Empty(await client.GetRatesAsync(From, To, CancellationToken.None));
    }

    private static StubHttpMessageHandler NeverResponding() => new(async (_, cancellationToken) =>
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return new HttpResponseMessage();
    });

    private static FrankfurterClient CreateClient(HttpMessageHandler handler, TimeSpan? timeout = null) =>
        new(
            new HttpClient(handler)
            {
                BaseAddress = new Uri("https://rates.test/"),
                Timeout = timeout ?? TimeSpan.FromSeconds(10),
            },
            NullLogger<FrankfurterClient>.Instance);
}
