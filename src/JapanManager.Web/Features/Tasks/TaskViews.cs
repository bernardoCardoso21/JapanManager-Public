using JapanManager.Web.Features.Expenses;

namespace JapanManager.Web.Features.Tasks;

public enum TaskGrouping
{
    Section,
    Phase,
}

public enum TaskUrgency
{
    None,
    Overdue,
    DueSoon,
}

public sealed record TaskFilter(RelocationTaskStatus? Status = null, TaskPhase? Phase = null);

public sealed record TaskItem(RelocationTask Task, string SectionName, TaskUrgency Urgency, Expense? LinkedExpense);

public sealed record TaskGroup(string Name, int DoneCount, int TotalCount, IReadOnlyList<TaskItem> Tasks)
{
    // Rounded down, so 100% means everything is done.
    public int? Progress => TotalCount == 0 ? null : DoneCount * 100 / TotalCount;
}
