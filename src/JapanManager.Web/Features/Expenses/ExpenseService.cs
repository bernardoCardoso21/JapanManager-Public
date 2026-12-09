using JapanManager.Web.Data;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.Expenses;

public class ExpenseService(
    IDbContextFactory<AppDbContext> contextFactory,
    SettingsService settingsService,
    ExchangeRateService exchangeRateService,
    UserClock userClock,
    TimeProvider timeProvider)
{
    // Keeps converted amounts and totals within what Money can hold.
    private const decimal MaxAmount = 1_000_000_000m;

    public static List<ValidationError> Validate(ExpenseInput input, DateOnly today)
    {
        var errors = new List<ValidationError>();
        var paid = input.Status == ExpenseStatus.Paid;

        if (string.IsNullOrWhiteSpace(input.Description))
        {
            errors.Add(new(nameof(ExpenseInput.Description), "Enter a description."));
        }

        if (input.Status == ExpenseStatus.Skipped)
        {
            errors.Add(new(nameof(ExpenseInput.Status), "Choose planned or paid."));
        }

        if (!paid || input.PlannedAmount is not null)
        {
            errors.AddRange(ValidateAmount(input.PlannedAmount, input.Currency, nameof(ExpenseInput.PlannedAmount)));
        }

        if (paid)
        {
            errors.AddRange(ValidateAmount(input.ActualAmount, input.Currency, nameof(ExpenseInput.ActualAmount)));
            errors.AddRange(ValidatePaymentDate(input.Date, today, nameof(ExpenseInput.Date)));
            errors.AddRange(ValidateMethod(input.PaymentMethod, nameof(ExpenseInput.PaymentMethod)));
        }
        else if (input.ActualAmount is not null)
        {
            errors.Add(new(nameof(ExpenseInput.ActualAmount), "A planned expense can't have an actual amount."));
        }

        return errors;
    }

    public async Task<ExpenseList> GetListAsync(ExpenseFilter filter, CancellationToken cancellationToken)
    {
        var today = await userClock.GetTodayAsync(cancellationToken);
        var settings = await settingsService.GetAsync(cancellationToken);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var categoryNames = await context.Categories.AsNoTracking()
            .ToDictionaryAsync(category => category.Id, category => category.Name, cancellationToken);
        var expenses = await context.Expenses.AsNoTracking()
            .Where(expense => filter.From == null || expense.Date >= filter.From)
            .Where(expense => filter.To == null || expense.Date <= filter.To)
            .Where(expense => filter.Bucket == null || expense.Bucket == filter.Bucket)
            .Where(expense => filter.Status == null
                ? expense.Status != ExpenseStatus.Skipped
                : expense.Status == filter.Status)
            .Where(expense => filter.CategoryId == null || expense.CategoryId == filter.CategoryId)
            .ToListAsync(cancellationToken);

        return new ExpenseList(
            expenses
                .OrderByDescending(expense => expense.Date)
                .ThenByDescending(expense => expense.CreatedAt)
                .ThenBy(expense => expense.Description, StringComparer.OrdinalIgnoreCase)
                .Select(expense => new ExpenseItem(
                    expense,
                    categoryNames[expense.CategoryId],
                    expense.RateEurJpy ?? settings.PlanningRateEurJpy,
                    expense.Status == ExpenseStatus.Planned && expense.Date < today))
                .ToList());
    }

    // The planned expenses, plus the one that is already linked even if it has been paid.
    public async Task<IReadOnlyList<Expense>> GetLinkableAsync(Guid? linkedId, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Expenses.AsNoTracking()
            .Where(expense => expense.Status == ExpenseStatus.Planned || expense.Id == linkedId)
            .OrderBy(expense => expense.Date)
            .ThenBy(expense => expense.Description)
            .ToListAsync(cancellationToken);
    }

    public async Task<ExpenseInput> CreateInputAsync(CancellationToken cancellationToken) =>
        new() { Date = await userClock.GetTodayAsync(cancellationToken) };

    public async Task<ExpenseInput?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var expense = await context.Expenses.AsNoTracking()
            .SingleOrDefaultAsync(other => other.Id == id, cancellationToken);

        return expense is null
            ? null
            : new ExpenseInput
            {
                Id = expense.Id,
                Date = expense.Date,
                Description = expense.Description,
                CategoryId = expense.CategoryId,
                Bucket = expense.Bucket,
                Status = expense.Status,
                Currency = expense.Amount.Currency,
                PlannedAmount = expense.Planned?.Amount,
                ActualAmount = expense.Actual?.Amount,
                PaymentMethod = expense.PaymentMethod,
                Notes = expense.Notes,
            };
    }

    public async Task<IReadOnlyList<ValidationError>> SaveAsync(
        ExpenseInput input,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var errors = Validate(input, await userClock.GetTodayAsync(cancellationToken));
        if (!await context.Categories.AnyAsync(category => category.Id == input.CategoryId, cancellationToken))
        {
            errors.Add(new(nameof(ExpenseInput.CategoryId), "Choose a category."));
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        var expense = await context.Expenses.SingleOrDefaultAsync(other => other.Id == input.Id, cancellationToken);
        if (expense is null)
        {
            expense = await CreateAsync(input, cancellationToken);
            context.Expenses.Add(expense);
        }
        else
        {
            await ApplyAsync(expense, input, cancellationToken);
        }

        await context.SaveChangesAsync(cancellationToken);
        return errors;
    }

    // Expects validated input, and leaves saving to the caller.
    public async Task<Expense> CreateAsync(ExpenseInput input, CancellationToken cancellationToken)
    {
        var expense = new Expense { Id = input.Id, CreatedAt = timeProvider.GetUtcNow() };
        await ApplyAsync(expense, input, cancellationToken);
        return expense;
    }

    // Returns null if the expense is already paid or no longer exists.
    public async Task<ExpensePayment?> StartPaymentAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var expense = await context.Expenses.AsNoTracking()
            .SingleOrDefaultAsync(
                other => other.Id == id && other.Status == ExpenseStatus.Planned,
                cancellationToken);

        return expense is null
            ? null
            : new ExpensePayment
            {
                ExpenseId = expense.Id,
                Description = expense.Description,
                Planned = expense.Amount,
                Amount = expense.Amount.Amount,
                Date = await userClock.GetTodayAsync(cancellationToken),
                Method = expense.PaymentMethod,
            };
    }

    public async Task<IReadOnlyList<ValidationError>> MarkPaidAsync(
        ExpensePayment payment,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var errors = await ApplyPaymentAsync(context, payment, cancellationToken);
        if (errors.Count == 0)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return errors;
    }

    // Leaves saving to the caller, so that a linked task can be completed in the same transaction.
    public async Task<IReadOnlyList<ValidationError>> ApplyPaymentAsync(
        AppDbContext context,
        ExpensePayment payment,
        CancellationToken cancellationToken)
    {
        var expense = await context.Expenses
            .SingleOrDefaultAsync(other => other.Id == payment.ExpenseId, cancellationToken);
        if (expense is not { Status: ExpenseStatus.Planned })
        {
            return [new(nameof(ExpensePayment.Amount), "This expense is already paid or no longer exists.")];
        }

        var currency = expense.Amount.Currency;
        var today = await userClock.GetTodayAsync(cancellationToken);
        List<ValidationError> errors =
        [
            .. ValidateAmount(payment.Amount, currency, nameof(ExpensePayment.Amount)),
            .. ValidatePaymentDate(payment.Date, today, nameof(ExpensePayment.Date)),
            .. ValidateMethod(payment.Method, nameof(ExpensePayment.Method)),
        ];
        if (errors.Count > 0)
        {
            return errors;
        }

        var rate = await exchangeRateService.GetOrFetchAsync(payment.Date, cancellationToken);
        expense.Status = ExpenseStatus.Paid;
        expense.Actual = ToMoney(payment.Amount, currency);
        expense.Date = payment.Date;
        expense.PaymentMethod = payment.Method;
        expense.RateEurJpy = rate.EurJpy;
        return errors;
    }

    // A planned entry of a recurring rule is marked as skipped instead, so that it isn't generated again.
    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var skipped = await context.Expenses
            .Where(expense => expense.Id == id
                && expense.RecurringRuleId != null
                && expense.Status == ExpenseStatus.Planned)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(expense => expense.Status, ExpenseStatus.Skipped),
                cancellationToken);

        if (skipped > 0)
        {
            await context.Tasks.Where(task => task.PlannedExpenseId == id).ExecuteUpdateAsync(
                setters => setters.SetProperty(task => task.PlannedExpenseId, (Guid?)null),
                cancellationToken);
        }
        else
        {
            // The database clears the link of any task that points to it.
            await context.Expenses
                .Where(expense => expense.Id == id
                    && (expense.RecurringRuleId == null || expense.Status != ExpenseStatus.Skipped))
                .ExecuteDeleteAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task RestoreAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context.Expenses
            .Where(expense => expense.Id == id && expense.Status == ExpenseStatus.Skipped)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(expense => expense.Status, ExpenseStatus.Planned),
                cancellationToken);
    }

    private async Task ApplyAsync(Expense expense, ExpenseInput input, CancellationToken cancellationToken)
    {
        if (input.Status == ExpenseStatus.Planned)
        {
            expense.RateEurJpy = null;
        }
        else if (expense.RateEurJpy is null || expense.Date != input.Date)
        {
            expense.RateEurJpy = (await exchangeRateService.GetOrFetchAsync(input.Date, cancellationToken)).EurJpy;
        }

        expense.Date = input.Date;
        expense.Description = input.Description.Trim();
        expense.CategoryId = input.CategoryId;
        expense.Bucket = input.Bucket;
        expense.Status = input.Status;
        expense.Planned = ToMoney(input.PlannedAmount, input.Currency);
        expense.Actual = ToMoney(input.ActualAmount, input.Currency);
        expense.PaymentMethod = input.PaymentMethod;
        expense.Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim();
    }

    private static Money? ToMoney(decimal? amount, Currency currency) =>
        amount is { } value ? new Money(value, currency) : null;

    public static IEnumerable<ValidationError> ValidateAmount(
        decimal? amount,
        Currency currency,
        string field,
        bool allowZero = false)
    {
        var message = amount switch
        {
            null => "Enter an amount.",
            < 0 when allowZero => "The amount can't be negative.",
            <= 0 when !allowZero => "The amount must be greater than 0.",
            > MaxAmount => "The amount is too large.",
            { } value when !Money.HasValidPrecision(value, currency) => currency == Currency.JPY
                ? "Yen amounts can't have decimals."
                : "Euro amounts can have at most 2 decimals.",
            _ => null,
        };
        return message is null ? [] : [new(field, message)];
    }

    private static IEnumerable<ValidationError> ValidatePaymentDate(DateOnly date, DateOnly today, string field) =>
        date > today ? [new(field, "The payment date can't be in the future.")] : [];

    private static IEnumerable<ValidationError> ValidateMethod(PaymentMethod? method, string field) =>
        method is null ? [new(field, "Choose a payment method.")] : [];
}
