using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Budget;

public enum BudgetLevel
{
    Normal,
    Amber,
    Red,
}

// The relocation expenses, without skipped ones. StartingAmount is null until it is set.
public sealed record FundSummary(Money? StartingAmount, IReadOnlyList<Expense> Expenses, decimal PlanningRate)
{
    // Includes the planned amounts of expenses that have been paid since.
    public Money PlannedTotal(Currency currency) => Expenses.TotalPlanned(PlanningRate, currency);

    public Money Paid(Currency currency) => Expenses.TotalPaid(currency);

    public Money RemainingPlanned(Currency currency) => Expenses.TotalUnpaid(PlanningRate, currency);

    public Money? Left(Currency currency) =>
        StartingAmount is null
            ? null
            : StartingAmount.ConvertTo(currency, PlanningRate) - Paid(currency) - RemainingPlanned(currency);
}

// One category's living expenses in a month, without skipped ones. Budget is the entry that applies to the month.
public sealed record CategoryBudget(
    Category Category,
    MonthlyBudget? Budget,
    IReadOnlyList<Expense> Expenses,
    decimal PlanningRate)
{
    private const decimal AmberShare = 0.8m;

    public Money Spent(Currency currency) => Expenses.TotalPaid(currency);

    public Money Planned(Currency currency) => Expenses.TotalUnpaid(PlanningRate, currency);

    // These compare in the budget's own currency, so they don't change with the display currency.
    public Money? Remaining => Budget is { Amount: var budget }
        ? budget - Spent(budget.Currency) - Planned(budget.Currency)
        : null;

    // Rounded down, so that it reaches 80 and 100 together with the level.
    public int? Percentage => SpentShare is { } share ? (int)decimal.Min(share * 100m, int.MaxValue) : null;

    public BudgetLevel Level => SpentShare switch
    {
        >= 1m => BudgetLevel.Red,
        >= AmberShare => BudgetLevel.Amber,
        null when IsSpentWithZeroBudget => BudgetLevel.Red,
        _ => BudgetLevel.Normal,
    };

    public bool IsSpentWithZeroBudget =>
        Budget is { Amount: { Amount: 0 } budget } && Spent(budget.Currency).Amount > 0;

    // How much of the bar is filled, from 0 to 100.
    public int BarPercentage => Percentage is { } percentage
        ? Math.Min(percentage, 100)
        : IsSpentWithZeroBudget ? 100 : 0;

    private decimal? SpentShare => Budget is { Amount: { Amount: > 0 } budget }
        ? Spent(budget.Currency).Amount / budget.Amount
        : null;
}

// Items have a budget or expenses in the month. OtherCategories have neither.
public sealed record MonthSummary(
    DateOnly Month,
    IReadOnlyList<CategoryBudget> Items,
    IReadOnlyList<Category> OtherCategories,
    decimal PlanningRate)
{
    public Money Budget(Currency currency) =>
        Money.Total(
            Items
                .Select(item => item.Budget)
                .OfType<MonthlyBudget>()
                .Select(budget => (budget.Amount, PlanningRate)),
            currency);

    public Money Spent(Currency currency) => Items.SelectMany(item => item.Expenses).TotalPaid(currency);

    public Money Planned(Currency currency) =>
        Items.SelectMany(item => item.Expenses).TotalUnpaid(PlanningRate, currency);

    public Money Remaining(Currency currency) => Budget(currency) - Spent(currency) - Planned(currency);
}
