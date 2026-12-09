using JapanManager.Web.Services;

namespace JapanManager.Web.Features.WorkHours;

public class Job
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string Name { get; set; } = "";

    public Money HourlyRate { get; set; } = new(0m, Currency.JPY);

    public bool Active { get; set; } = true;
}
