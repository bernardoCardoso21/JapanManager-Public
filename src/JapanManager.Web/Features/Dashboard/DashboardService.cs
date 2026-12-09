using JapanManager.Web.Features.Documents;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Features.Tasks;
using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Dashboard;

public class DashboardService(
    TaskService taskService,
    ExpenseService expenseService,
    DocumentService documentService,
    SettingsService settingsService,
    UserClock userClock)
{
    // Overdue tasks and planned expenses, and those due within the days that tasks count as due soon.
    // Document expiries are listed further ahead, because renewing one takes longer.
    public async Task<IReadOnlyList<Deadline>> GetDeadlinesAsync(CancellationToken cancellationToken)
    {
        var today = await userClock.GetTodayAsync(cancellationToken);
        var groups = await taskService.GetGroupsAsync(TaskGrouping.Section, new TaskFilter(), cancellationToken);
        var expenses = await expenseService.GetListAsync(
            new ExpenseFilter(To: today.AddDays(TaskService.DueSoonDays), Status: ExpenseStatus.Planned),
            cancellationToken);
        var documents = await documentService.GetGroupsAsync(
            new DocumentFilter(ExpiringOnly: true),
            cancellationToken);

        var tasks = groups
            .SelectMany(group => group.Tasks)
            .Where(item => item.Urgency != TaskUrgency.None)
            .Select(item => (item.Task.Title, item.Task.DueDate, Overdue: item.Urgency == TaskUrgency.Overdue))
            .Select(task => task.DueDate is { } date
                ? new Deadline(task.Title, date, task.Overdue, DeadlineKind.Task)
                : throw new InvalidOperationException($"The urgent task {task.Title} has no due date."));

        return tasks
            .Concat(expenses.Items.Select(item => new Deadline(
                item.Expense.Description,
                item.Expense.Date,
                item.IsOverdue,
                DeadlineKind.Expense,
                item.Expense.Amount)))
            .Concat(documents.SelectMany(group => group.Documents).Select(item => item.Document.ExpiryDate is { } date
                ? new Deadline(
                    item.Document.Name,
                    date,
                    item.Level == ExpiryLevel.Expired,
                    DeadlineKind.Document,
                    IsUrgent: item.Level == ExpiryLevel.Urgent)
                : throw new InvalidOperationException($"The expiring document {item.Document.Name} has no date.")))
            .OrderBy(deadline => deadline.Date)
            .ThenBy(deadline => deadline.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<Countdown> GetCountdownAsync(CancellationToken cancellationToken)
    {
        var today = await userClock.GetTodayAsync(cancellationToken);
        var settings = await settingsService.GetAsync(cancellationToken);
        return Countdown.For(today, settings.DepartureDate, settings.ClassStartDate);
    }
}
