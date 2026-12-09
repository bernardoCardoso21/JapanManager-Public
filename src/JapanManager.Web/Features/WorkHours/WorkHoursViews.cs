using JapanManager.Web.Services;

namespace JapanManager.Web.Features.WorkHours;

public enum LimitStatus
{
    Ok,
    Near,
    Reached,
    Over,
}

public enum LimitKind
{
    Weekly,
    Daily,
}

public sealed record DayMinutes(DateOnly Date, int Minutes);

// Start is the week's Monday for a weekly limit, or the day for a daily limit.
public sealed record LimitWarning(LimitKind Kind, DateOnly Start, int LimitHours, int TotalMinutes, bool IsBreak);

public sealed record ShiftSaveResult(IReadOnlyList<ValidationError> Errors, IReadOnlyList<LimitWarning> Warnings)
{
    public bool Saved => Errors.Count == 0 && Warnings.Count == 0;
}

public sealed record ShiftRow(Shift Shift, int WorkedMinutes, Money Pay)
{
    public bool EndsNextDay => Shift.EndTime <= Shift.StartTime;
}

public sealed record DayLimit(DateOnly Date, int Minutes, int LimitHours)
{
    public LimitStatus Status => WorkHoursCalculator.Status(Minutes, LimitHours);
}

// Shifts lists every shift with minutes in the week, including one that starts the Sunday before.
public sealed record WorkWeek(
    DateOnly WeekStart,
    DateOnly Today,
    int TotalMinutes,
    int LimitHours,
    bool IsBreakWeek,
    int BreakDays,
    IReadOnlyList<ShiftRow> Shifts,
    IReadOnlyList<DayLimit> BreakDayLimits)
{
    public LimitStatus Status => WorkHoursCalculator.Status(TotalMinutes, LimitHours);
}

public sealed record MonthIncome(int Month, Money Gross);

// Settings only accept a threshold greater than 0.
public sealed record IncomeSummary(int Year, IReadOnlyList<MonthIncome> Months, Money Total, Money? Threshold)
{
    public int? ThresholdPercentage =>
        Threshold is { } threshold ? (int)decimal.Min(100m, Total.Amount * 100m / threshold.Amount) : null;

    public bool IsAboveThreshold => Threshold is { } threshold && Total > threshold;
}

public sealed record WorkCard(bool HasJobs, WorkWeek Week);
