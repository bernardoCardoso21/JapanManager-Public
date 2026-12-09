namespace JapanManager.Web.Features.WorkHours;

public class BreakPeriod
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string Name { get; set; } = "";

    public DateOnly StartDate { get; set; }

    // Inclusive.
    public DateOnly EndDate { get; set; }
}
