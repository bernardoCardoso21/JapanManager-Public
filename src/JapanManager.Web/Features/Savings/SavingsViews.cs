using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Savings;

public sealed record AccountBalance(Account Account, BalanceSnapshot? Latest);

// The balances that count on a date, and the rate that converts them.
public sealed record SavingsPoint(DateOnly Date, IReadOnlyList<Money> Balances, RateLookup Rate)
{
    public Money Total(Currency currency) =>
        Money.Total(Balances.Select(balance => (balance, Rate.EurJpy)), currency);
}

// Current counts active accounts only. History has one point per snapshot date and keeps inactive accounts.
public sealed record SavingsOverview(
    IReadOnlyList<AccountBalance> Accounts,
    SavingsPoint Current,
    IReadOnlyList<SavingsPoint> History,
    SavingsGoal? Goal)
{
    public bool HasBalances => Current.Balances.Count > 0;

    // Rounded down, so that 100 means the goal is reached.
    public int? GoalPercentage => Goal is { Target: var target }
        ? (int)decimal.Floor(Current.Total(target.Currency).Amount / target.Amount * 100m)
        : null;
}

// Existing names the accounts that already have a balance on the date. Nothing is saved while it isn't empty.
public sealed record BalancesResult(IReadOnlyList<ValidationError> Errors, IReadOnlyList<string> Existing)
{
    public bool Saved => Errors.Count == 0 && Existing.Count == 0;
}

public enum RunwayBasis
{
    Spending,
    Budgets,
}

// Months is null when the average spending is zero. PeriodStart is the first month of the spending average.
public sealed record Runway(bool HasBalances, RunwayBasis Basis, DateOnly PeriodStart, decimal? Months);
