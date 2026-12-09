using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Budget;

public class RelocationFundInput
{
    public Currency Currency { get; set; } = Currency.EUR;

    public decimal? Amount { get; set; }
}

// What the form and the seed file provide.
public class MonthlyBudgetInput
{
    public Guid CategoryId { get; set; }

    public DateOnly Month { get; set; }

    public Currency Currency { get; set; } = Currency.JPY;

    public decimal? Amount { get; set; }

    public string? Reason { get; set; }
}
