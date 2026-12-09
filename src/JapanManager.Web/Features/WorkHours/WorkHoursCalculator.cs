using JapanManager.Web.Features.Settings;
using JapanManager.Web.Services;

namespace JapanManager.Web.Features.WorkHours;

public static class WorkHoursCalculator
{
    private const int MinutesPerDay = 24 * 60;

    // An end at or before the start means the shift ends the next day. Equal times are rejected by validation.
    public static int DurationMinutes(TimeOnly start, TimeOnly end)
    {
        var minutes = MinuteOfDay(end) - MinuteOfDay(start);
        return minutes <= 0 ? minutes + MinutesPerDay : minutes;
    }

    public static int WorkedMinutes(Shift shift) =>
        DurationMinutes(shift.StartTime, shift.EndTime) - shift.BreakMinutes;

    // When the break was taken isn't recorded, so it comes off the day with more minutes, or the first day on a tie.
    public static IReadOnlyList<DayMinutes> SplitByDay(Shift shift)
    {
        var duration = DurationMinutes(shift.StartTime, shift.EndTime);
        var first = Math.Min(duration, MinutesPerDay - MinuteOfDay(shift.StartTime));
        var second = duration - first;

        if (first >= second)
        {
            (first, second) = Deduct(first, second, shift.BreakMinutes);
        }
        else
        {
            (second, first) = Deduct(second, first, shift.BreakMinutes);
        }

        return new[] { new DayMinutes(shift.Date, first), new DayMinutes(shift.Date.AddDays(1), second) }
            .Where(day => day.Minutes > 0)
            .ToList();
    }

    public static Money Pay(Shift shift) =>
        Money.Round(WorkedMinutes(shift) * shift.HourlyRate.Amount / 60m, Currency.JPY);

    public static LimitStatus Status(int minutes, int limitHours)
    {
        var limitMinutes = limitHours * 60;
        return minutes switch
        {
            _ when minutes > limitMinutes => LimitStatus.Over,
            _ when minutes == limitMinutes => LimitStatus.Reached,
            _ when minutes * 100 >= limitMinutes * 80 => LimitStatus.Near,
            _ => LimitStatus.Ok,
        };
    }

    // A week gets the break limit only if every day is in a break, which is the safer choice.
    public static int WeeklyLimitHours(DateOnly weekStart, IReadOnlyList<BreakPeriod> breaks, AppSettings settings) =>
        IsBreakWeek(weekStart, breaks) ? settings.BreakWeeklyHourLimit : settings.TermWeeklyHourLimit;

    public static bool IsBreakWeek(DateOnly weekStart, IReadOnlyList<BreakPeriod> breaks) =>
        Enumerable.Range(0, 7).All(offset => IsInBreak(weekStart.AddDays(offset), breaks));

    public static int? DailyLimitHours(DateOnly date, IReadOnlyList<BreakPeriod> breaks, AppSettings settings) =>
        IsInBreak(date, breaks) ? settings.BreakDailyHourLimit : null;

    public static bool IsInBreak(DateOnly date, IReadOnlyList<BreakPeriod> breaks) =>
        breaks.Any(period => period.StartDate <= date && date <= period.EndDate);

    private static int MinuteOfDay(TimeOnly time) => time.Hour * 60 + time.Minute;

    private static (int Main, int Other) Deduct(int main, int other, int breakMinutes)
    {
        var fromMain = Math.Min(main, breakMinutes);
        return (main - fromMain, Math.Max(0, other - (breakMinutes - fromMain)));
    }
}
