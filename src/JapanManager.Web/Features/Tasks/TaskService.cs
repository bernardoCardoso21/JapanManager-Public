using JapanManager.Web.Data;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.Tasks;

public class TaskService(
    IDbContextFactory<AppDbContext> contextFactory,
    ExpenseService expenseService,
    UserClock userClock,
    TimeProvider timeProvider)
{
    public const int DueSoonDays = 7;

    public static TaskUrgency GetUrgency(RelocationTask task, DateOnly today)
    {
        if (task.Status == RelocationTaskStatus.Done || task.DueDate is not { } dueDate)
        {
            return TaskUrgency.None;
        }

        if (dueDate < today)
        {
            return TaskUrgency.Overdue;
        }

        return dueDate <= today.AddDays(DueSoonDays) ? TaskUrgency.DueSoon : TaskUrgency.None;
    }

    public static List<ValidationError> Validate(RelocationTask task)
    {
        var errors = new List<ValidationError>();

        if (string.IsNullOrWhiteSpace(task.Title))
        {
            errors.Add(new(nameof(RelocationTask.Title), "Enter a title."));
        }

        if (!string.IsNullOrWhiteSpace(task.Link) && !WebLink.IsWebLink(task.Link.Trim()))
        {
            errors.Add(new(nameof(RelocationTask.Link), "The link must start with http:// or https://."));
        }

        return errors;
    }

    public async Task<IReadOnlyList<TaskGroup>> GetGroupsAsync(
        TaskGrouping grouping,
        TaskFilter filter,
        CancellationToken cancellationToken)
    {
        var today = await userClock.GetTodayAsync(cancellationToken);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var sections = await context.TaskSections.AsNoTracking()
            .OrderBy(section => section.SortOrder)
            .ToListAsync(cancellationToken);
        var tasks = await context.Tasks.AsNoTracking().ToListAsync(cancellationToken);
        var linkedIds = tasks.Select(task => task.PlannedExpenseId).OfType<Guid>().ToList();
        var expenses = await context.Expenses.AsNoTracking()
            .Where(expense => linkedIds.Contains(expense.Id))
            .ToDictionaryAsync(expense => expense.Id, cancellationToken);
        var sectionNames = sections.ToDictionary(section => section.Id, section => section.Name);

        var groups = grouping == TaskGrouping.Section
            ? sections.Select(section => (section.Name, Tasks: tasks.Where(task => task.SectionId == section.Id)))
            : Enum.GetValues<TaskPhase>()
                .Select(phase => (Name: phase.Label(), Tasks: tasks.Where(task => task.Phase == phase)));

        var filtered = filter != new TaskFilter();

        return groups
            .Select(group => new TaskGroup(
                group.Name,
                group.Tasks.Count(task => task.Status == RelocationTaskStatus.Done),
                group.Tasks.Count(),
                group.Tasks
                    .Where(task => filter.Status is null || task.Status == filter.Status)
                    .Where(task => filter.Phase is null || task.Phase == filter.Phase)
                    .OrderBy(task => task.Status == RelocationTaskStatus.Done)
                    .ThenBy(task => task.DueDate ?? DateOnly.MaxValue)
                    .ThenBy(task => task.Priority)
                    .ThenBy(task => task.Title, StringComparer.OrdinalIgnoreCase)
                    .Select(task => new TaskItem(
                        task,
                        sectionNames[task.SectionId],
                        GetUrgency(task, today),
                        task.PlannedExpenseId is { } expenseId ? expenses.GetValueOrDefault(expenseId) : null))
                    .ToList()))
            .Where(group => !filtered || group.Tasks.Count > 0)
            .ToList();
    }

    public async Task<RelocationTask?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Tasks.AsNoTracking().SingleOrDefaultAsync(task => task.Id == id, cancellationToken);
    }

    // Also checks that the section and linked expense exist.
    public async Task<IReadOnlyList<ValidationError>> ValidateAsync(
        RelocationTask task,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var errors = Validate(task);
        if (!await context.TaskSections.AnyAsync(section => section.Id == task.SectionId, cancellationToken))
        {
            var index = errors.FindIndex(error => error.Field == nameof(RelocationTask.Link));
            errors.Insert(
                index < 0 ? errors.Count : index,
                new(nameof(RelocationTask.SectionId), "Choose a section."));
        }

        if (task.PlannedExpenseId is { } expenseId
            && !await context.Expenses.AnyAsync(
                expense => expense.Id == expenseId && expense.Status != ExpenseStatus.Skipped,
                cancellationToken))
        {
            errors.Add(new(nameof(RelocationTask.PlannedExpenseId), "This expense no longer exists."));
        }

        return errors;
    }

    // With a payment, the linked expense is marked as paid in the same transaction.
    public async Task<IReadOnlyList<ValidationError>> SaveAsync(
        RelocationTask task,
        ExpensePayment? payment,
        CancellationToken cancellationToken)
    {
        var errors = await ValidateAsync(task, cancellationToken);
        if (errors.Count > 0)
        {
            return errors;
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        if (payment is not null)
        {
            var paymentErrors = await expenseService.ApplyPaymentAsync(context, payment, cancellationToken);
            if (paymentErrors.Count > 0)
            {
                return paymentErrors;
            }
        }

        task.Title = task.Title.Trim();
        task.Notes = TrimToNull(task.Notes);
        task.Link = TrimToNull(task.Link);

        var existing = await context.Tasks.AsNoTracking()
            .SingleOrDefaultAsync(other => other.Id == task.Id, cancellationToken);
        var now = timeProvider.GetUtcNow();

        task.CreatedAt = existing?.CreatedAt ?? now;
        task.CompletedAt = task.Status == RelocationTaskStatus.Done ? existing?.CompletedAt ?? now : null;

        if (existing is null)
        {
            context.Tasks.Add(task);
        }
        else
        {
            context.Tasks.Update(task);
        }

        await context.SaveChangesAsync(cancellationToken);
        return errors;
    }

    // With a payment, the linked expense is marked as paid in the same transaction.
    public async Task<IReadOnlyList<ValidationError>> SetDoneAsync(
        Guid id,
        bool done,
        ExpensePayment? payment,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var task = await context.Tasks.SingleOrDefaultAsync(other => other.Id == id, cancellationToken);

        if (payment is not null)
        {
            var errors = await expenseService.ApplyPaymentAsync(context, payment, cancellationToken);
            if (errors.Count > 0)
            {
                return errors;
            }
        }

        // The task may be gone, or already in the wanted state, if another tab changed it.
        if (task is not null && task.Status == RelocationTaskStatus.Done != done)
        {
            task.Status = done ? RelocationTaskStatus.Done : RelocationTaskStatus.Todo;
            task.CompletedAt = done ? timeProvider.GetUtcNow() : null;
        }

        await context.SaveChangesAsync(cancellationToken);
        return [];
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context.Tasks.Where(task => task.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    private static string? TrimToNull(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
