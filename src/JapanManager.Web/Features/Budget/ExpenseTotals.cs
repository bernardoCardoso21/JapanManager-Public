using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Budget;

// Planned amounts convert at the planning rate, and paid amounts at the rate saved with the payment.
public static class ExpenseTotals
{
    public static Money TotalPlanned(this IEnumerable<Expense> expenses, decimal planningRate, Currency currency) =>
        Money.Total(
            expenses.Select(expense => expense.Planned).OfType<Money>().Select(planned => (planned, planningRate)),
            currency);

    public static Money TotalUnpaid(this IEnumerable<Expense> expenses, decimal planningRate, Currency currency) =>
        expenses.Where(expense => expense.Status == ExpenseStatus.Planned).TotalPlanned(planningRate, currency);

    public static Money TotalPaid(this IEnumerable<Expense> expenses, Currency currency) =>
        Money.Total(
            expenses
                .Where(expense => expense.Status == ExpenseStatus.Paid)
                .Select(expense => (
                    expense.Amount,
                    expense.RateEurJpy
                        ?? throw new InvalidOperationException($"Expense {expense.Id} is paid but has no rate."))),
            currency);
}
