using JapanManager.Web.Data;
using JapanManager.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.Expenses;

// NextDate is null for a rule that is paused or has no dates left.
public sealed record RecurringRuleItem(RecurringRule Rule, string CategoryName, DateOnly? NextDate);

public class RecurringExpenseService(
    IDbContextFactory<AppDbContext> contextFactory,
    UserClock userClock,
    TimeProvider timeProvider)
{
    // SQLite's extended result codes.
    private const int ForeignKeyViolation = 787;
    private const int UniqueViolation = 2067;

    // Returns null if the rule has no entry in that month.
    public static DateOnly? GetDateInMonth(RecurringRule rule, DateOnly month)
    {
        var day = Math.Min(rule.DayOfMonth, DateTime.DaysInMonth(month.Year, month.Month));
        var date = new DateOnly(month.Year, month.Month, day);
        return date < rule.StartDate || date > rule.EndDate ? null : date;
    }

    // The next date on the schedule, whether or not its entry has already been paid, moved or skipped.
    public static DateOnly? GetNextDate(RecurringRule rule, DateOnly today)
    {
        if (!rule.Active)
        {
            return null;
        }

        var earliest = today > rule.StartDate ? today : rule.StartDate;
        var month = earliest.FirstOfMonth();
        return GetDateInMonth(rule, month) is { } date && date >= earliest
            ? date
            : GetDateInMonth(rule, month.AddMonths(1));
    }

    public static List<ValidationError> Validate(RecurringRuleInput input)
    {
        var errors = new List<ValidationError>();

        if (string.IsNullOrWhiteSpace(input.Description))
        {
            errors.Add(new(nameof(RecurringRuleInput.Description), "Enter a description."));
        }

        errors.AddRange(
            ExpenseService.ValidateAmount(input.Amount, input.Currency, nameof(RecurringRuleInput.Amount)));

        if (input.DayOfMonth is < 1 or > 31)
        {
            errors.Add(new(nameof(RecurringRuleInput.DayOfMonth), "Enter a day from 1 to 31."));
        }

        if (input.EndDate < input.StartDate)
        {
            errors.Add(new(nameof(RecurringRuleInput.EndDate), "The end date can't be before the start date."));
        }

        return errors;
    }

    // Adds the missing entries for the current and next month. Safe to call on every page load.
    public async Task GenerateAsync(CancellationToken cancellationToken)
    {
        var currentMonth = (await userClock.GetTodayAsync(cancellationToken)).FirstOfMonth();
        DateOnly[] months = [currentMonth, currentMonth.AddMonths(1)];

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rules = await context.RecurringRules.AsNoTracking()
            .Where(rule => rule.Active)
            .ToListAsync(cancellationToken);
        var generated = (await context.Expenses
                .Where(expense => expense.RecurringRuleId != null && expense.RecurringMonth >= currentMonth)
                .Select(expense => new { expense.RecurringRuleId, expense.RecurringMonth })
                .ToListAsync(cancellationToken))
            .Select(entry => (entry.RecurringRuleId, entry.RecurringMonth))
            .ToHashSet();

        foreach (var rule in rules)
        {
            foreach (var month in months)
            {
                if (!generated.Contains((rule.Id, month)) && GetDateInMonth(rule, month) is { } date)
                {
                    await AddEntryAsync(context, rule, month, date, cancellationToken);
                }
            }
        }
    }

    public async Task<IReadOnlyList<RecurringRuleItem>> GetListAsync(CancellationToken cancellationToken)
    {
        var today = await userClock.GetTodayAsync(cancellationToken);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var categoryNames = await context.Categories.AsNoTracking()
            .ToDictionaryAsync(category => category.Id, category => category.Name, cancellationToken);
        var rules = await context.RecurringRules.AsNoTracking().ToListAsync(cancellationToken);

        return rules
            .Select(rule => new RecurringRuleItem(rule, categoryNames[rule.CategoryId], GetNextDate(rule, today)))
            .OrderBy(item => item.NextDate ?? DateOnly.MaxValue)
            .ThenBy(item => item.Rule.Description, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<RecurringRuleInput> CreateInputAsync(CancellationToken cancellationToken) =>
        new() { StartDate = await userClock.GetTodayAsync(cancellationToken) };

    public async Task<RecurringRuleInput?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rule = await context.RecurringRules.AsNoTracking()
            .SingleOrDefaultAsync(other => other.Id == id, cancellationToken);

        return rule is null
            ? null
            : new RecurringRuleInput
            {
                Id = rule.Id,
                Description = rule.Description,
                Currency = rule.Amount.Currency,
                Amount = rule.Amount.Amount,
                CategoryId = rule.CategoryId,
                Bucket = rule.Bucket,
                PaymentMethod = rule.PaymentMethod,
                DayOfMonth = rule.DayOfMonth,
                StartDate = rule.StartDate,
                EndDate = rule.EndDate,
            };
    }

    // Entries that were already generated keep their values.
    public async Task<IReadOnlyList<ValidationError>> SaveAsync(
        RecurringRuleInput input,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var errors = Validate(input);
        if (!await context.Categories.AnyAsync(category => category.Id == input.CategoryId, cancellationToken))
        {
            errors.Add(new(nameof(RecurringRuleInput.CategoryId), "Choose a category."));
        }

        if (errors.Count > 0 || input.Amount is not { } amount)
        {
            return errors;
        }

        var money = new Money(amount, input.Currency);
        var rule = await context.RecurringRules.SingleOrDefaultAsync(other => other.Id == input.Id, cancellationToken);
        if (rule is null)
        {
            rule = new RecurringRule { Id = input.Id, Amount = money };
            context.RecurringRules.Add(rule);
        }

        rule.Description = input.Description.Trim();
        rule.Amount = money;
        rule.CategoryId = input.CategoryId;
        rule.Bucket = input.Bucket;
        rule.PaymentMethod = input.PaymentMethod;
        rule.DayOfMonth = input.DayOfMonth;
        rule.StartDate = input.StartDate;
        rule.EndDate = input.EndDate;

        await context.SaveChangesAsync(cancellationToken);
        return errors;
    }

    public async Task SetActiveAsync(Guid id, bool active, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context.RecurringRules.Where(rule => rule.Id == id).ExecuteUpdateAsync(
            setters => setters.SetProperty(rule => rule.Active, active),
            cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        // The database keeps the rule's expenses and clears their link.
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context.RecurringRules.Where(rule => rule.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    private async Task AddEntryAsync(
        AppDbContext context,
        RecurringRule rule,
        DateOnly month,
        DateOnly date,
        CancellationToken cancellationToken)
    {
        context.Expenses.Add(new Expense
        {
            Date = date,
            Description = rule.Description,
            CategoryId = rule.CategoryId,
            Bucket = rule.Bucket,
            Status = ExpenseStatus.Planned,
            Planned = rule.Amount,
            PaymentMethod = rule.PaymentMethod,
            RecurringRuleId = rule.Id,
            RecurringMonth = month,
            CreatedAt = timeProvider.GetUtcNow(),
        });

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqliteException
        {
            SqliteExtendedErrorCode: UniqueViolation or ForeignKeyViolation,
        })
        {
            // Another tab generated this entry or deleted the rule in the meantime, so there is nothing to add.
            context.ChangeTracker.Clear();
        }
    }
}
