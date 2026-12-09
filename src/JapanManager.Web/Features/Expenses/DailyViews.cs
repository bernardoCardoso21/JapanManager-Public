using JapanManager.Web.Features.Budget;
using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Expenses;

public sealed record DayTotal(DateOnly Date, Money Spent);

// The month of Today, limited to the categories that count toward the daily allowance.
public sealed record DailySummary(
    DateOnly Today,
    IReadOnlyList<Category> Categories,
    IReadOnlyList<MonthlyBudget> Budgets,
    IReadOnlyList<Expense> Expenses,
    decimal PlanningRate)
{
    private const decimal AmberShare = 1.2m;

    public Money SpentToday(Currency currency) =>
        Expenses.Where(expense => expense.Date == Today).TotalPaid(currency);

    // What can be spent today, rounded for display. Null if no daily category has a budget.
    public Money? Allowance(Currency currency) =>
        ExactAllowance(currency) is { } allowance ? Money.Round(allowance, currency) : null;

    // How far the month is over its budget, including today. Null if the budget wasn't exceeded before today.
    public Money? Overspent(Currency currency) =>
        LeftBeforeToday(currency) is { Amount: < 0 } left ? SpentToday(currency) - left : null;

    public BudgetLevel? Level(Currency currency)
    {
        if (ExactAllowance(currency) is not { } allowance)
        {
            return null;
        }

        var spent = SpentToday(currency).Amount;
        return spent <= allowance ? BudgetLevel.Normal
            : spent <= allowance * AmberShare ? BudgetLevel.Amber
            : BudgetLevel.Red;
    }

    // Every day of the month, including days without spending.
    public IReadOnlyList<DayTotal> Days(Currency currency)
    {
        var expenses = Expenses.ToLookup(expense => expense.Date);
        return Enumerable.Range(0, DaysInMonth)
            .Select(Today.FirstOfMonth().AddDays)
            .Select(date => new DayTotal(date, expenses[date].TotalPaid(currency)))
            .ToList();
    }

    private int DaysInMonth => DateTime.DaysInMonth(Today.Year, Today.Month);

    private decimal? ExactAllowance(Currency currency) =>
        LeftBeforeToday(currency) is { } left
            ? decimal.Max(left.Amount, 0m) / (DaysInMonth - Today.Day + 1)
            : null;

    private Money? LeftBeforeToday(Currency currency) =>
        Budgets.Count == 0
            ? null
            : Money.Total(Budgets.Select(budget => (budget.Amount, PlanningRate)), currency)
                - Expenses.Where(expense => expense.Date < Today).TotalPaid(currency);
}
