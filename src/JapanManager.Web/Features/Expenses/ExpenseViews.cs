using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Expenses;

public sealed record ExpenseFilter(
    DateOnly? From = null,
    DateOnly? To = null,
    ExpenseBucket? Bucket = null,
    ExpenseStatus? Status = null,
    Guid? CategoryId = null);

// EurJpy is the saved rate of a paid expense, or the planning rate of a planned one.
public sealed record ExpenseItem(Expense Expense, string CategoryName, decimal EurJpy, bool IsOverdue);

public sealed record ExpenseList(IReadOnlyList<ExpenseItem> Items)
{
    public Money PlannedTotal(Currency currency) => Total(ExpenseStatus.Planned, currency);

    public Money PaidTotal(Currency currency) => Total(ExpenseStatus.Paid, currency);

    private Money Total(ExpenseStatus status, Currency currency) =>
        Money.Total(
            Items
                .Where(item => item.Expense.Status == status)
                .Select(item => (item.Expense.Amount, item.EurJpy)),
            currency);
}
