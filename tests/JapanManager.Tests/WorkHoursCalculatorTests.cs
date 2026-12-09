using JapanManager.Web.Features.Settings;
using JapanManager.Web.Features.WorkHours;
using JapanManager.Web.Services;

namespace JapanManager.Tests;

public sealed class WorkHoursCalculatorTests
{
    // Monday.
    private static readonly DateOnly Monday = new(2027, 4, 12);
    private static readonly AppSettings Settings = new();

    [Fact]
    public void DurationMinutes_SameDay_ReturnsWholeMinutes()
    {
        Assert.Equal(270, WorkHoursCalculator.DurationMinutes(new TimeOnly(9, 15), new TimeOnly(13, 45)));
    }

    [Fact]
    public void DurationMinutes_EndBeforeStart_EndsNextDay()
    {
        Assert.Equal(480, WorkHoursCalculator.DurationMinutes(new TimeOnly(22, 0), new TimeOnly(6, 0)));
    }

    [Fact]
    public void DurationMinutes_EndAtMidnight_EndsNextDay()
    {
        Assert.Equal(120, WorkHoursCalculator.DurationMinutes(new TimeOnly(22, 0), new TimeOnly(0, 0)));
    }

    [Fact]
    public void WorkedMinutes_WithBreak_DeductsBreak()
    {
        var shift = CreateShift(Monday, 9, 0, 17, 0, breakMinutes: 60);

        Assert.Equal(420, WorkHoursCalculator.WorkedMinutes(shift));
    }

    [Fact]
    public void SplitByDay_SameDay_ReturnsOneDay()
    {
        var shift = CreateShift(Monday, 9, 0, 17, 0, breakMinutes: 45);

        Assert.Equal([new DayMinutes(Monday, 435)], WorkHoursCalculator.SplitByDay(shift));
    }

    [Fact]
    public void SplitByDay_NightShift_CountsMinutesAfterMidnightOnNextDay()
    {
        var shift = CreateShift(Monday, 22, 0, 3, 0);

        Assert.Equal(
            [new DayMinutes(Monday, 120), new DayMinutes(Monday.AddDays(1), 180)],
            WorkHoursCalculator.SplitByDay(shift));
    }

    [Fact]
    public void SplitByDay_NightShiftWithBreak_DeductsBreakFromLongerDay()
    {
        var shift = CreateShift(Monday, 22, 0, 3, 0, breakMinutes: 30);

        Assert.Equal(
            [new DayMinutes(Monday, 120), new DayMinutes(Monday.AddDays(1), 150)],
            WorkHoursCalculator.SplitByDay(shift));
    }

    [Fact]
    public void SplitByDay_EqualDays_DeductsBreakFromFirstDay()
    {
        var shift = CreateShift(Monday, 22, 0, 2, 0, breakMinutes: 30);

        Assert.Equal(
            [new DayMinutes(Monday, 90), new DayMinutes(Monday.AddDays(1), 120)],
            WorkHoursCalculator.SplitByDay(shift));
    }

    [Fact]
    public void SplitByDay_BreakLongerThanLongerDay_DeductsExcessFromOtherDay()
    {
        var shift = CreateShift(Monday, 23, 0, 2, 0, breakMinutes: 150);

        Assert.Equal(
            [new DayMinutes(Monday, 30)],
            WorkHoursCalculator.SplitByDay(shift));
    }

    [Fact]
    public void SplitByDay_EndAtMidnight_StaysOnStartDay()
    {
        var shift = CreateShift(Monday, 20, 0, 0, 0);

        Assert.Equal([new DayMinutes(Monday, 240)], WorkHoursCalculator.SplitByDay(shift));
    }

    [Fact]
    public void Pay_WholeHours_MultipliesRate()
    {
        var shift = CreateShift(Monday, 9, 0, 13, 0, rate: 1_100m);

        Assert.Equal(new Money(4_400m, Currency.JPY), WorkHoursCalculator.Pay(shift));
    }

    [Fact]
    public void Pay_HalfYen_RoundsAwayFromZero()
    {
        // 1 minute at ¥1,050 per hour = ¥17.5.
        var shift = CreateShift(Monday, 9, 0, 9, 1, rate: 1_050m);

        Assert.Equal(new Money(18m, Currency.JPY), WorkHoursCalculator.Pay(shift));
    }

    [Fact]
    public void Pay_BelowHalfYen_RoundsDown()
    {
        // 2 minutes at ¥1,000 per hour = ¥33.33.
        var shift = CreateShift(Monday, 9, 0, 9, 2, rate: 1_000m);

        Assert.Equal(new Money(33m, Currency.JPY), WorkHoursCalculator.Pay(shift));
    }

    [Fact]
    public void Pay_WithBreak_PaysWorkedMinutesOnly()
    {
        var shift = CreateShift(Monday, 9, 0, 17, 0, breakMinutes: 60, rate: 1_200m);

        Assert.Equal(new Money(8_400m, Currency.JPY), WorkHoursCalculator.Pay(shift));
    }

    [Theory]
    [InlineData(0, LimitStatus.Ok)]
    [InlineData(1343, LimitStatus.Ok)]
    [InlineData(1344, LimitStatus.Near)]
    [InlineData(1679, LimitStatus.Near)]
    [InlineData(1680, LimitStatus.Reached)]
    [InlineData(1681, LimitStatus.Over)]
    public void Status_AgainstTwentyEightHours_ReturnsBand(int minutes, LimitStatus expected)
    {
        Assert.Equal(expected, WorkHoursCalculator.Status(minutes, 28));
    }

    [Fact]
    public void WeeklyLimitHours_NoBreak_ReturnsTermLimit()
    {
        Assert.Equal(28, WorkHoursCalculator.WeeklyLimitHours(Monday, [], Settings));
    }

    [Fact]
    public void WeeklyLimitHours_WeekFullyInsideBreak_ReturnsBreakLimit()
    {
        BreakPeriod[] breaks = [CreateBreak(Monday.AddDays(-3), Monday.AddDays(20))];

        Assert.Equal(40, WorkHoursCalculator.WeeklyLimitHours(Monday, breaks, Settings));
    }

    [Fact]
    public void WeeklyLimitHours_BreakCoversExactlyTheWeek_ReturnsBreakLimit()
    {
        BreakPeriod[] breaks = [CreateBreak(Monday, Monday.AddDays(6))];

        Assert.Equal(40, WorkHoursCalculator.WeeklyLimitHours(Monday, breaks, Settings));
    }

    [Fact]
    public void WeeklyLimitHours_WeekPartlyInsideBreak_ReturnsTermLimit()
    {
        BreakPeriod[] breaks = [CreateBreak(Monday.AddDays(2), Monday.AddDays(20))];

        Assert.Equal(28, WorkHoursCalculator.WeeklyLimitHours(Monday, breaks, Settings));
    }

    [Fact]
    public void WeeklyLimitHours_WeekOutsideBreak_ReturnsTermLimit()
    {
        BreakPeriod[] breaks = [CreateBreak(Monday.AddDays(7), Monday.AddDays(20))];

        Assert.Equal(28, WorkHoursCalculator.WeeklyLimitHours(Monday, breaks, Settings));
    }

    [Fact]
    public void WeeklyLimitHours_AdjacentBreaksCoverWeek_ReturnsBreakLimit()
    {
        BreakPeriod[] breaks =
        [
            CreateBreak(Monday.AddDays(-10), Monday.AddDays(2)),
            CreateBreak(Monday.AddDays(3), Monday.AddDays(10)),
        ];

        Assert.Equal(40, WorkHoursCalculator.WeeklyLimitHours(Monday, breaks, Settings));
    }

    [Fact]
    public void WeeklyLimitHours_CustomSettings_UsesSettings()
    {
        var settings = new AppSettings { TermWeeklyHourLimit = 20, BreakWeeklyHourLimit = 30 };
        BreakPeriod[] breaks = [CreateBreak(Monday, Monday.AddDays(6))];

        Assert.Equal(20, WorkHoursCalculator.WeeklyLimitHours(Monday.AddDays(7), breaks, settings));
        Assert.Equal(30, WorkHoursCalculator.WeeklyLimitHours(Monday, breaks, settings));
    }

    [Fact]
    public void DailyLimitHours_InsideBreak_ReturnsBreakDailyLimit()
    {
        BreakPeriod[] breaks = [CreateBreak(Monday, Monday)];

        Assert.Equal(8, WorkHoursCalculator.DailyLimitHours(Monday, breaks, Settings));
    }

    [Fact]
    public void DailyLimitHours_OutsideBreak_ReturnsNull()
    {
        BreakPeriod[] breaks = [CreateBreak(Monday, Monday)];

        Assert.Null(WorkHoursCalculator.DailyLimitHours(Monday.AddDays(1), breaks, Settings));
    }

    internal static Shift CreateShift(
        DateOnly date,
        int startHour,
        int startMinute,
        int endHour,
        int endMinute,
        int breakMinutes = 0,
        decimal rate = 1_000m) =>
        new()
        {
            Date = date,
            StartTime = new TimeOnly(startHour, startMinute),
            EndTime = new TimeOnly(endHour, endMinute),
            BreakMinutes = breakMinutes,
            HourlyRate = new Money(rate, Currency.JPY),
        };

    internal static BreakPeriod CreateBreak(DateOnly start, DateOnly end) =>
        new() { Name = "Break", StartDate = start, EndDate = end };
}
