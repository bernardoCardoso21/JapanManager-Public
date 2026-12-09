using JapanManager.Web.Data;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.Expenses;

public class CategoryService(IDbContextFactory<AppDbContext> contextFactory)
{
    public async Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Categories.AsNoTracking()
            .OrderBy(category => category.SortOrder)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ValidationError>> AddAsync(
        string name,
        bool countsTowardDaily,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var categories = await context.Categories.ToListAsync(cancellationToken);

        var errors = ValidateName(name, categories);
        if (errors.Count > 0)
        {
            return errors;
        }

        var sortOrder = categories.Count == 0 ? 1 : categories.Max(category => category.SortOrder) + 1;
        context.Categories.Add(new Category
        {
            Name = name.Trim(),
            CountsTowardDaily = countsTowardDaily,
            SortOrder = sortOrder,
        });
        await context.SaveChangesAsync(cancellationToken);
        return errors;
    }

    public async Task<IReadOnlyList<ValidationError>> RenameAsync(
        Guid id,
        string name,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var categories = await context.Categories.ToListAsync(cancellationToken);

        var errors = ValidateName(name, categories.Where(category => category.Id != id));
        if (errors.Count > 0)
        {
            return errors;
        }

        if (categories.Find(category => category.Id == id) is { } target)
        {
            target.Name = name.Trim();
            await context.SaveChangesAsync(cancellationToken);
        }

        return errors;
    }

    public async Task SetCountsTowardDailyAsync(
        Guid id,
        bool countsTowardDaily,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context.Categories.Where(category => category.Id == id).ExecuteUpdateAsync(
            setters => setters.SetProperty(category => category.CountsTowardDaily, countsTowardDaily),
            cancellationToken);
    }

    public async Task MoveAsync(Guid id, int offset, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var categories = await context.Categories
            .OrderBy(category => category.SortOrder)
            .ToListAsync(cancellationToken);

        var from = categories.FindIndex(category => category.Id == id);
        var to = from + offset;
        if (from < 0 || to < 0 || to >= categories.Count)
        {
            return;
        }

        (categories[from].SortOrder, categories[to].SortOrder) = (categories[to].SortOrder, categories[from].SortOrder);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ValidationError>> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        // Checked first because a budget can't be removed, so clearing the other uses wouldn't help.
        if (await context.MonthlyBudgets.AnyAsync(budget => budget.CategoryId == id, cancellationToken))
        {
            return [new(nameof(Category.Id), "This category has a monthly budget, so its history is kept.")];
        }

        if (await context.Expenses.AnyAsync(expense => expense.CategoryId == id, cancellationToken))
        {
            return
            [
                new(
                    nameof(Category.Id),
                    "This category is in use. Change or delete its expenses first, including skipped ones."),
            ];
        }

        if (await context.RecurringRules.AnyAsync(rule => rule.CategoryId == id, cancellationToken))
        {
            return [new(nameof(Category.Id), "This category is in use. Change or delete its recurring expenses first.")];
        }

        await context.Categories.Where(category => category.Id == id).ExecuteDeleteAsync(cancellationToken);
        return [];
    }

    private static List<ValidationError> ValidateName(string name, IEnumerable<Category> others)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return [new(nameof(Category.Name), "Enter a name.")];
        }

        return others.Any(category => string.Equals(category.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
            ? [new(nameof(Category.Name), "A category with this name already exists.")]
            : [];
    }
}
