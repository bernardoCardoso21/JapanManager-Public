using System.Globalization;
using System.Text.Json;

namespace JapanManager.Web.Services;

public sealed record PublishedRate(DateOnly Date, decimal EurJpy);

public class FrankfurterClient(HttpClient httpClient, ILogger<FrankfurterClient> logger)
{
    // Returns the rates published in the range. If none was published on the first day,
    // the result starts with the last rate before the range.
    // Any failure is logged and returns an empty list.
    public async Task<IReadOnlyList<PublishedRate>> GetRatesAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        // Without providers=ecb, the API blends many sources and returns rates for weekends too.
        var uri = string.Create(
            CultureInfo.InvariantCulture,
            $"v2/rates?base=EUR&quotes=JPY&providers=ecb&from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");

        try
        {
            using var response = await httpClient.GetAsync(uri, cancellationToken);
            response.EnsureSuccessStatusCode();

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var rows = await JsonSerializer.DeserializeAsync<List<RateRow?>>(
                stream,
                JsonSerializerOptions.Web,
                cancellationToken);

            var rates = new List<PublishedRate>();
            foreach (var row in rows ?? [])
            {
                if (row is not { Date: { } date, Base: "EUR", Quote: "JPY", Rate: > 0 and var rate })
                {
                    logger.LogWarning("The exchange rate response for {From} to {To} has an invalid row.", from, to);
                    return [];
                }

                rates.Add(new PublishedRate(date, rate));
            }

            if (rates.Count == 0)
            {
                logger.LogWarning("The exchange rate response for {From} to {To} has no rates.", from, to);
            }

            return rates;
        }
        catch (Exception exception) when (
            exception is HttpRequestException or JsonException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning(exception, "Couldn't fetch exchange rates for {From} to {To}.", from, to);
            return [];
        }
    }

    private sealed record RateRow(DateOnly? Date, string? Base, string? Quote, decimal Rate);
}
