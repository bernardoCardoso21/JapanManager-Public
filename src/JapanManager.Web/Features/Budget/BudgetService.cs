using JapanManager.Web.Data;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.Budget;

public class BudgetService(
    IDbContextFactory<AppDbContext> contextFactory,
    SettingsService settingsService,
    TimeProvider timeProvider)
{
    // SQLite's extended result codes.
    private const int PrimaryKeyViolation = 1555;
    private const int UniqueViolation = 2067;

    public static List<ValidationError> Validate(MonthlyBudgetInput input)
    {
        var errors = ExpenseService
            .ValidateAmount(input.Amount, input.Currency, nameof(MonthlyBudgetInput.Amount), allowZero: true)
            .ToList();

        if (input.Month != input.Month.FirstOfMonth())
        {
            errors.Add(new(nameof(MonthlyBudgetInput.Month), "The month must be its first day."));
        }

        return errors;
    }

    public async Task<FundSummary> GetFundAsync(CancellationToken cancellationToken)
    {
        var settings = await settingsService.GetAsync(cancellationToken);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var fund = await context.RelocationFunds.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var expenses = await context.Expenses.AsNoTracking()
            .Where(expense => expense.Bucket == ExpenseBucket.Relocation && expense.Status != ExpenseStatus.Skipped)
            .ToListAsync(cancellationToken);

        return new FundSummary(fund?.StartingAmount, expenses, settings.PlanningRateEurJpy);
    }

    public async Task<IReadOnlyList<ValidationError>> SaveFundAsync(
        RelocationFundInput input,
        CancellationToken cancellationToken)
    {
        var errors = ExpenseService
            .ValidateAmount(input.Amount, input.Currency, nameof(RelocationFundInput.Amount))
            .ToList();
        if (errors.Count > 0 || input.Amount is not { } amount)
        {
            return errors;
        }

        var startingAmount = new Money(amount, input.Currency);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (await context.RelocationFunds.SingleOrDefaultAsync(cancellationToken) is { } fund)
        {
            fund.StartingAmount = startingAmount;
        }
        else
        {
            context.RelocationFunds.Add(new RelocationFund { StartingAmount = startingAmount });
        }

        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return errors;
        }
        catch (DbUpdateException exception) when (IsDuplicate(exception))
        {
            // Another tab added the fund in the meantime, so this time it is updated.
            return await SaveFundAsync(input, cancellationToken);
        }
    }

    public async Task<MonthSummary> GetMonthAsync(DateOnly month, CancellationToken cancellationToken)
    {
        var settings = await settingsService.GetAsync(cancellationToken);
        var nextMonth = month.AddMonths(1);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var categories = await context.Categories.AsNoTracking()
            .OrderBy(category => category.SortOrder)
            .ToListAsync(cancellationToken);
        var budgets = (await context.MonthlyBudgets.AsNoTracking()
                .Where(budget => budget.Month <= month)
                .ToListAsync(cancellationToken))
            .ToLookup(budget => budget.CategoryId);
        var expenses = (await context.Expenses.AsNoTracking()
                .Where(expense => expense.Bucket == ExpenseBucket.Living
                    && expense.Status != ExpenseStatus.Skipped
                    && expense.Date >= month
                    && expense.Date < nextMonth)
                .ToListAsync(cancellationToken))
            .ToLookup(expense => expense.CategoryId);

        var items = categories
            .Select(category => new CategoryBudget(
                category,
                FindApplicable(budgets[category.Id], month),
                expenses[category.Id].ToList(),
                settings.PlanningRateEurJpy))
            .ToLookup(item => item.Budget is not null || item.Expenses.Count > 0);

        return new MonthSummary(
            month,
            items[true].ToList(),
            items[false].Select(item => item.Category).ToList(),
            settings.PlanningRateEurJpy);
    }

    public async Task<IReadOnlyList<ValidationError>> SaveMonthlyBudgetAsync(
        MonthlyBudgetInput input,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var errors = Validate(input);
        if (!await context.Categories.AnyAsync(category => category.Id == input.CategoryId, cancellationToken))
        {
            errors.Add(new(nameof(MonthlyBudgetInput.CategoryId), "This category no longer exists."));
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        var budgets = await context.MonthlyBudgets
            .Where(budget => budget.CategoryId == input.CategoryId)
            .ToListAsync(cancellationToken);
        Apply(context, budgets, input);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return errors;
        }
        catch (DbUpdateException exception) when (IsDuplicate(exception))
        {
            // Another tab added this month's entry in the meantime, so this time it is updated.
            return await SaveMonthlyBudgetAsync(input, cancellationToken);
        }
    }

    // Expects validated input and the category's tracked budgets, and leaves saving to the caller.
    public void Apply(AppDbContext context, List<MonthlyBudget> budgets, MonthlyBudgetInput input)
    {
        if (input.Amount is not { } amount)
        {
            throw new ArgumentException("The input has no amount.", nameof(input));
        }

        var newAmount = new Money(amount, input.Currency);
        var reason = string.IsNullOrWhiteSpace(input.Reason) ? null : input.Reason.Trim();
        var current = FindApplicable(budgets, input.Month);
        var oldAmount = current?.Amount;
        var now = timeProvider.GetUtcNow();
        if (current?.Month == input.Month)
        {
            if (current.Amount == newAmount && current.Reason == reason)
            {
                return;
            }

            current.Amount = newAmount;
            current.Reason = reason;
        }
        else
        {
            var added = new MonthlyBudget
            {
                CategoryId = input.CategoryId,
                Month = input.Month,
                Amount = newAmount,
                Reason = reason,
                CreatedAt = now,
            };
            budgets.Add(added);
            context.MonthlyBudgets.Add(added);
        }

        context.MonthlyBudgetChanges.Add(new MonthlyBudgetChange
        {
            CategoryId = input.CategoryId,
            Month = input.Month,
            OldAmount = oldAmount,
            NewAmount = newAmount,
            Reason = reason,
            ChangedAt = now,
        });
    }

    // Newest first.
    public async Task<IReadOnlyList<MonthlyBudgetChange>> GetHistoryAsync(
        Guid categoryId,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var changes = await context.MonthlyBudgetChanges.AsNoTracking()
            .Where(change => change.CategoryId == categoryId)
            .ToListAsync(cancellationToken);

        // SQLite can't order by DateTimeOffset.
        return changes
            .OrderByDescending(change => change.ChangedAt)
            .ThenByDescending(change => change.Month)
            .ToList();
    }

    private static bool IsDuplicate(DbUpdateException exception) =>
        exception.InnerException is SqliteException
        {
            SqliteExtendedErrorCode: PrimaryKeyViolation or UniqueViolation,
        };

    private static MonthlyBudget? FindApplicable(IEnumerable<MonthlyBudget> budgets, DateOnly month) =>
        budgets.Where(budget => budget.Month <= month).MaxBy(budget => budget.Month);
}
