namespace JapanManager.Web.Services;

public class ExchangeRate
{
    // The date the rate was published for, which can be earlier than the date requested.
    public DateOnly Date { get; set; }

    public decimal EurJpy { get; set; }

    public DateTimeOffset FetchedAt { get; set; }
}
