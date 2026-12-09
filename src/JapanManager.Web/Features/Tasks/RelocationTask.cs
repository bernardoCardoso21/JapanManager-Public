namespace JapanManager.Web.Features.Tasks;

public class RelocationTask
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string Title { get; set; } = "";

    public Guid SectionId { get; set; }

    public TaskPhase Phase { get; set; } = TaskPhase.PreDeparture;

    public RelocationTaskStatus Status { get; set; } = RelocationTaskStatus.Todo;

    public TaskPriority Priority { get; set; } = TaskPriority.Medium;

    public DateOnly? DueDate { get; set; }

    public string? Notes { get; set; }

    public string? Link { get; set; }

    public Guid? PlannedExpenseId { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
