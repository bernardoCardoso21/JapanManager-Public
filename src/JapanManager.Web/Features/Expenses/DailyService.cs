using JapanManager.Web.Data;
using JapanManager.Web.Features.Budget;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.Expenses;

public class DailyService(
    IDbContextFactory<AppDbContext> contextFactory,
    BudgetService budgetService,
    ExpenseService expenseService,
    SettingsService settingsService,
    UserClock userClock)
{
    public async Task<DailySummary> GetAsync(CancellationToken cancellationToken)
    {
        var today = await userClock.GetTodayAsync(cancellationToken);
        var month = await budgetService.GetMonthAsync(today.FirstOfMonth(), cancellationToken);
        var items = month.Items.Where(item => item.Category.CountsTowardDaily).ToList();

        return new DailySummary(
            today,
            items.Select(item => item.Category)
                .Concat(month.OtherCategories.Where(category => category.CountsTowardDaily))
                .OrderBy(category => category.SortOrder)
                .ToList(),
            items.Select(item => item.Budget).OfType<MonthlyBudget>().ToList(),
            items.SelectMany(item => item.Expenses).ToList(),
            month.PlanningRate);
    }

    public async Task<QuickAddInput> CreateInputAsync(CancellationToken cancellationToken)
    {
        var today = await userClock.GetTodayAsync(cancellationToken);
        var settings = await settingsService.GetAsync(cancellationToken);

        return new QuickAddInput
        {
            Currency = today >= settings.DepartureDate ? Currency.JPY : Currency.EUR,
            PaymentMethod = await FindLastMethodAsync(cancellationToken) ?? PaymentMethod.Cash,
        };
    }

    // Saving the same input again updates its expense instead of adding another one.
    public async Task<IReadOnlyList<ValidationError>> SaveAsync(
        QuickAddInput input,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var category = await context.Categories.AsNoTracking()
            .SingleOrDefaultAsync(other => other.Id == input.CategoryId, cancellationToken);

        var errors = await expenseService.SaveAsync(
            new ExpenseInput
            {
                Id = input.Id,
                Date = await userClock.GetTodayAsync(cancellationToken),
                Description = string.IsNullOrWhiteSpace(input.Note) ? category?.Name ?? "" : input.Note,
                CategoryId = input.CategoryId,
                Bucket = ExpenseBucket.Living,
                Status = ExpenseStatus.Paid,
                Currency = input.Currency,
                ActualAmount = input.Amount,
                PaymentMethod = input.PaymentMethod,
            },
            cancellationToken);

        // The description is only missing when the category is, which has its own error.
        return errors
            .Where(error => error.Field != nameof(ExpenseInput.Description))
            .Select(error => error.Field == nameof(ExpenseInput.ActualAmount)
                ? error with { Field = nameof(QuickAddInput.Amount) }
                : error)
            .ToList();
    }

    // Only looks at daily categories, so that paying the rent doesn't change the default.
    private async Task<PaymentMethod?> FindLastMethodAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var expenses = context.Expenses.AsNoTracking()
            .Where(expense => expense.Bucket == ExpenseBucket.Living
                && expense.Status == ExpenseStatus.Paid
                && context.Categories.Any(category => category.Id == expense.CategoryId && category.CountsTowardDaily));
        var lastDate = await expenses.MaxAsync(expense => (DateOnly?)expense.Date, cancellationToken);
        var latest = await expenses.Where(expense => expense.Date == lastDate).ToListAsync(cancellationToken);

        // SQLite can't order by DateTimeOffset.
        return latest.MaxBy(expense => expense.CreatedAt)?.PaymentMethod;
    }
}
