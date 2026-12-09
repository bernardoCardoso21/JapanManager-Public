using JapanManager.Web.Data;
using JapanManager.Web.Features.Budget;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.Savings;

public class RunwayService(
    IDbContextFactory<AppDbContext> contextFactory,
    SavingsService savingsService,
    BudgetService budgetService,
    UserClock userClock)
{
    private const int AveragedMonths = 3;

    // Computed in yen, so that the figure doesn't change with the display currency.
    public async Task<Runway> GetAsync(CancellationToken cancellationToken)
    {
        var today = await userClock.GetTodayAsync(cancellationToken);
        var month = today.FirstOfMonth();
        var periodStart = month.AddMonths(-AveragedMonths);
        var savings = await savingsService.GetOverviewAsync(cancellationToken);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var paid = context.Expenses.AsNoTracking()
            .Where(expense => expense.Bucket == ExpenseBucket.Living && expense.Status == ExpenseStatus.Paid);

        decimal spending;
        int months;
        RunwayBasis basis;
        if (await paid.AnyAsync(expense => expense.Date <= periodStart, cancellationToken))
        {
            var expenses = await paid
                .Where(expense => expense.Date >= periodStart && expense.Date < month)
                .ToListAsync(cancellationToken);
            (spending, months, basis) =
                (expenses.TotalPaid(Currency.JPY).Amount, AveragedMonths, RunwayBasis.Spending);
        }
        else
        {
            var budgets = await budgetService.GetMonthAsync(month, cancellationToken);
            (spending, months, basis) = (budgets.Budget(Currency.JPY).Amount, 1, RunwayBasis.Budgets);
        }

        return new Runway(
            savings.HasBalances,
            basis,
            periodStart,
            Months(savings.Current.Total(Currency.JPY).Amount, spending, months));
    }

    // savings ÷ (spending ÷ months), rounded down to one decimal. Dividing once keeps the average exact.
    private static decimal? Months(decimal savings, decimal spending, int months)
    {
        if (spending == 0)
        {
            return null;
        }

        return savings <= 0 ? 0m : decimal.Floor(savings * months * 10m / spending) / 10m;
    }
}
