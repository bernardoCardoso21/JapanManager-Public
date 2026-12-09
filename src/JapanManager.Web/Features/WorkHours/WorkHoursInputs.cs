namespace JapanManager.Web.Features.WorkHours;

public class JobInput
{
    public string Name { get; set; } = "";

    public decimal? HourlyRate { get; set; }

    public bool Active { get; set; } = true;
}

public class ShiftInput
{
    public Guid JobId { get; set; }

    public DateOnly Date { get; set; }

    public TimeOnly? StartTime { get; set; }

    public TimeOnly? EndTime { get; set; }

    public int? BreakMinutes { get; set; } = 0;

    public string? Notes { get; set; }
}

public class BreakPeriodInput
{
    public string Name { get; set; } = "";

    public DateOnly? StartDate { get; set; }

    public DateOnly? EndDate { get; set; }
}
