using System.Globalization;
using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Savings;

public static class SavingsLabels
{
    public static string Date(DateOnly date) => date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    public static string Rate(RateLookup rate) =>
        rate.Date is { } date ? $"rate of {Date(date)}" : "planning rate";

    public static string RateInFull(RateLookup rate) =>
        string.Create(CultureInfo.InvariantCulture, $"€1 = ¥{rate.EurJpy:0.####}, ")
        + (rate.Date is { } date ? $"European Central Bank rate of {Date(date)}" : "the planning rate");

    public static string Months(decimal months) =>
        string.Create(CultureInfo.InvariantCulture, $"{months:0.0} months");

    public static string Basis(Runway runway)
    {
        if (runway.Basis == RunwayBasis.Budgets)
        {
            return "Based on this month's budgets, until there are 3 full months of living expenses.";
        }

        var from = runway.PeriodStart.ToString("MMM yyyy", CultureInfo.InvariantCulture);
        var to = runway.PeriodStart.AddMonths(2).ToString("MMM yyyy", CultureInfo.InvariantCulture);
        return $"Based on average living spending, {from} to {to}.";
    }
}
