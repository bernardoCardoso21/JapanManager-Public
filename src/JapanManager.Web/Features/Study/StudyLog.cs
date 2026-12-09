namespace JapanManager.Web.Features.Study;

public class StudyLog
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public DateOnly Date { get; set; }

    public int Minutes { get; set; }

    public Guid ActivityId { get; set; }

    public StudyActivity? Activity { get; set; }

    public string? Notes { get; set; }
}
