namespace JapanManager.Web.Features.Study;

public sealed record Streaks(int Current, int Longest);

public sealed record DayTotal(DateOnly Date, int Minutes);

public sealed record ActivityTotal(string Name, int Minutes);

public sealed record StudySummary(
    DateOnly Today,
    Streaks Streaks,
    int WeekMinutes,
    int? WeeklyGoalMinutes,
    IReadOnlyList<DayTotal> Days,
    IReadOnlyList<ActivityTotal> Activities)
{
    // The real percentage, which can be over 100. Only the ring stops at 100%.
    public int? GoalPercentage => StudyService.GoalPercentage(WeekMinutes, WeeklyGoalMinutes);
}
