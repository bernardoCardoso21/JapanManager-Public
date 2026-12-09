using JapanManager.Web.Services;

namespace JapanManager.Web.Features.WorkHours;

public class Shift
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid JobId { get; set; }

    public Job? Job { get; set; }

    public DateOnly Date { get; set; }

    public TimeOnly StartTime { get; set; }

    // Earlier than StartTime when the shift ends the next day.
    public TimeOnly EndTime { get; set; }

    public int BreakMinutes { get; set; }

    // Copied from the job when the shift is created, so that a raise doesn't change past pay.
    public Money HourlyRate { get; set; } = new(0m, Currency.JPY);

    public string? Notes { get; set; }
}
