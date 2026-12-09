using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Savings;

public class SavingsGoal
{
    // A fixed key makes a second goal row impossible.
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000001");

    public Guid Id { get; set; } = SingletonId;

    public string Name { get; set; } = "";

    public required Money Target { get; set; }

    public DateOnly TargetDate { get; set; }
}
