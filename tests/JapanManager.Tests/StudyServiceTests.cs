using JapanManager.Web.Features.Settings;
using JapanManager.Web.Features.Study;
using JapanManager.Web.Services;

namespace JapanManager.Tests;

public sealed class StudyServiceTests : IDisposable
{
    // Wednesday.
    private static readonly DateOnly Today = new(2026, 12, 9);
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();
    private readonly SettingsService _settingsService;
    private readonly StudyService _service;

    public StudyServiceTests()
    {
        _settingsService = new SettingsService(_database);
        _service = new StudyService(_database, new UserClock(new FixedTimeProvider(Now), _settingsService));
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public void CalculateStreaks_NoLogs_ReturnsZero()
    {
        Assert.Equal(new Streaks(0, 0), StudyService.CalculateStreaks([], Today));
    }

    [Fact]
    public void CalculateStreaks_TodayOnly_ReturnsOne()
    {
        Assert.Equal(new Streaks(1, 1), StudyService.CalculateStreaks([Today], Today));
    }

    [Fact]
    public void CalculateStreaks_YesterdayOnly_KeepsStreakBecauseTodayIsNotOver()
    {
        Assert.Equal(new Streaks(1, 1), StudyService.CalculateStreaks([Today.AddDays(-1)], Today));
    }

    [Fact]
    public void CalculateStreaks_NoLogToday_CountsBackFromYesterday()
    {
        var dates = new[] { Today.AddDays(-1), Today.AddDays(-2), Today.AddDays(-3) };

        Assert.Equal(new Streaks(3, 3), StudyService.CalculateStreaks(dates, Today));
    }

    [Fact]
    public void CalculateStreaks_LastLogTwoDaysAgo_CurrentIsZero()
    {
        Assert.Equal(new Streaks(0, 1), StudyService.CalculateStreaks([Today.AddDays(-2)], Today));
    }

    [Fact]
    public void CalculateStreaks_SeveralLogsOnOneDay_CountAsOneDay()
    {
        var dates = new[] { Today, Today, Today.AddDays(-1), Today.AddDays(-1), Today.AddDays(-1) };

        Assert.Equal(new Streaks(2, 2), StudyService.CalculateStreaks(dates, Today));
    }

    [Fact]
    public void CalculateStreaks_GapThenGapFilled_RepairsStreak()
    {
        var withGap = new[] { Today, Today.AddDays(-1), Today.AddDays(-3), Today.AddDays(-4) };
        var repaired = withGap.Append(Today.AddDays(-2)).ToArray();

        Assert.Equal(new Streaks(2, 2), StudyService.CalculateStreaks(withGap, Today));
        Assert.Equal(new Streaks(5, 5), StudyService.CalculateStreaks(repaired, Today));
    }

    [Fact]
    public void CalculateStreaks_LongerRunInThePast_LongestIsThePastRun()
    {
        var dates = new[]
        {
            Today,
            Today.AddDays(-10), Today.AddDays(-11), Today.AddDays(-12), Today.AddDays(-13),
        };

        Assert.Equal(new Streaks(1, 4), StudyService.CalculateStreaks(dates, Today));
    }

    [Fact]
    public void CalculateStreaks_RunInProgressIsLongest_LongestIncludesCurrent()
    {
        var dates = new[] { Today, Today.AddDays(-1), Today.AddDays(-2), Today.AddDays(-10) };

        Assert.Equal(new Streaks(3, 3), StudyService.CalculateStreaks(dates, Today));
    }

    [Fact]
    public void CalculateStreaks_AcrossMonthAndYearEnd_CountsConsecutiveDays()
    {
        var today = new DateOnly(2027, 1, 2);
        var dates = new[] { new DateOnly(2026, 12, 30), new DateOnly(2026, 12, 31), new DateOnly(2027, 1, 1), today };

        Assert.Equal(new Streaks(4, 4), StudyService.CalculateStreaks(dates, today));
    }

    [Fact]
    public void CalculateStreaks_AcrossLeapDay_CountsConsecutiveDays()
    {
        var today = new DateOnly(2028, 3, 1);
        var dates = new[] { new DateOnly(2028, 2, 28), new DateOnly(2028, 2, 29), today };

        Assert.Equal(new Streaks(3, 3), StudyService.CalculateStreaks(dates, today));
    }

    [Theory]
    [InlineData(300, null, null)]
    [InlineData(0, 300, 0)]
    [InlineData(150, 300, 50)]
    [InlineData(300, 300, 100)]
    [InlineData(450, 300, 150)]
    public void GoalPercentage_ByMinutes_ReturnsRealPercentage(int minutes, int? goal, int? expected)
    {
        Assert.Equal(expected, StudyService.GoalPercentage(minutes, goal));
    }

    [Fact]
    public async Task GetSummaryAsync_LogsOnMondayAndSunday_WeekRunsMondayToSunday()
    {
        var activity = await AddActivityAsync("Textbook");
        await LogAsync(activity, new DateOnly(2026, 12, 6), 50);
        await LogAsync(activity, new DateOnly(2026, 12, 7), 30);
        await LogAsync(activity, Today, 20);

        var summary = await _service.GetSummaryAsync(CancellationToken.None);

        Assert.Equal(50, summary.WeekMinutes);
    }

    [Fact]
    public async Task GetSummaryAsync_TodayIsSunday_WeekStillStartsOnMonday()
    {
        var service = ServiceAt(new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero));
        var activity = await AddActivityAsync("Textbook");
        await LogAsync(activity, new DateOnly(2026, 12, 7), 10, service);
        await LogAsync(activity, new DateOnly(2026, 12, 6), 99, service);
        await LogAsync(activity, new DateOnly(2026, 12, 13), 5, service);

        var summary = await service.GetSummaryAsync(CancellationToken.None);

        Assert.Equal(15, summary.WeekMinutes);
    }

    [Fact]
    public async Task GetSummaryAsync_SameInstantInLisbonAndTokyo_GivesDifferentToday()
    {
        var lateEvening = new DateTimeOffset(2026, 12, 9, 20, 0, 0, TimeSpan.Zero);

        var lisbon = await ServiceAt(lateEvening).GetSummaryAsync(CancellationToken.None);
        var settings = await _settingsService.GetAsync(CancellationToken.None);
        settings.TimeZoneId = "Asia/Tokyo";
        await _settingsService.SaveAsync(settings, CancellationToken.None);
        var tokyo = await ServiceAt(lateEvening).GetSummaryAsync(CancellationToken.None);

        Assert.Equal(new DateOnly(2026, 12, 9), lisbon.Today);
        Assert.Equal(new DateOnly(2026, 12, 10), tokyo.Today);
    }

    [Fact]
    public async Task GetSummaryAsync_ChangingTimeZone_DoesNotMoveExistingLogs()
    {
        var activity = await AddActivityAsync("Textbook");
        await LogAsync(activity, Today, 30);
        var settings = await _settingsService.GetAsync(CancellationToken.None);
        settings.TimeZoneId = "Asia/Tokyo";
        await _settingsService.SaveAsync(settings, CancellationToken.None);
        var service = ServiceAt(new DateTimeOffset(2026, 12, 9, 20, 0, 0, TimeSpan.Zero));

        var summary = await service.GetSummaryAsync(CancellationToken.None);

        Assert.Equal(new Streaks(1, 1), summary.Streaks);
    }

    [Fact]
    public async Task GetSummaryAsync_NoGoal_HidesPercentageButKeepsMinutes()
    {
        var activity = await AddActivityAsync("Textbook");
        await LogAsync(activity, Today, 40);

        var summary = await _service.GetSummaryAsync(CancellationToken.None);

        Assert.Equal(40, summary.WeekMinutes);
        Assert.Null(summary.WeeklyGoalMinutes);
        Assert.Null(summary.GoalPercentage);
    }

    [Fact]
    public async Task GetSummaryAsync_GoalPartlyMet_ReturnsPercentage()
    {
        await SetGoalAsync(200);
        var activity = await AddActivityAsync("Textbook");
        await LogAsync(activity, Today, 50);

        var summary = await _service.GetSummaryAsync(CancellationToken.None);

        Assert.Equal(25, summary.GoalPercentage);
    }

    [Fact]
    public async Task GetSummaryAsync_GoalExceeded_ReturnsRealPercentageAbove100()
    {
        await SetGoalAsync(100);
        var activity = await AddActivityAsync("Textbook");
        await LogAsync(activity, Today, 150);

        var summary = await _service.GetSummaryAsync(CancellationToken.None);

        Assert.Equal(150, summary.GoalPercentage);
    }

    [Fact]
    public async Task GetSummaryAsync_Last30Days_ReturnsEveryDayWithEmptyDaysAtZero()
    {
        var activity = await AddActivityAsync("Textbook");
        await LogAsync(activity, Today, 20);
        await LogAsync(activity, Today, 25);
        await LogAsync(activity, Today.AddDays(-29), 10);
        await LogAsync(activity, Today.AddDays(-30), 99);

        var summary = await _service.GetSummaryAsync(CancellationToken.None);

        Assert.Equal(30, summary.Days.Count);
        Assert.Equal(Today.AddDays(-29), summary.Days[0].Date);
        Assert.Equal(10, summary.Days[0].Minutes);
        Assert.Equal(0, summary.Days[1].Minutes);
        Assert.Equal(new DayTotal(Today, 45), summary.Days[^1]);
    }

    [Fact]
    public async Task GetSummaryAsync_Last30Days_TotalsMinutesByActivityInSortOrder()
    {
        var textbook = await AddActivityAsync("Textbook");
        var anki = await AddActivityAsync("Anki");
        await AddActivityAsync("Listening");
        await LogAsync(textbook, Today, 20);
        await LogAsync(anki, Today, 15);
        await LogAsync(textbook, Today.AddDays(-5), 10);
        await LogAsync(anki, Today.AddDays(-40), 99);

        var summary = await _service.GetSummaryAsync(CancellationToken.None);

        Assert.Equal([new ActivityTotal("Textbook", 30), new ActivityTotal("Anki", 15)], summary.Activities);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(1440, true)]
    [InlineData(1441, false)]
    public async Task SaveAsync_Minutes_MustBeFrom1To1440(int minutes, bool valid)
    {
        var activity = await AddActivityAsync("Textbook");

        var errors = await _service.SaveAsync(NewLog(activity, Today, minutes), CancellationToken.None);

        Assert.Equal(valid, errors.Count == 0);
    }

    [Fact]
    public async Task SaveAsync_DateAfterToday_IsRejected()
    {
        var activity = await AddActivityAsync("Textbook");

        var errors = await _service.SaveAsync(NewLog(activity, Today.AddDays(1), 30), CancellationToken.None);

        Assert.Equal(nameof(StudyLog.Date), Assert.Single(errors).Field);
    }

    [Fact]
    public async Task SaveAsync_UnknownActivity_IsRejected()
    {
        var log = new StudyLog { Date = Today, Minutes = 30, ActivityId = Guid.NewGuid() };

        var errors = await _service.SaveAsync(log, CancellationToken.None);

        Assert.Equal(nameof(StudyLog.ActivityId), Assert.Single(errors).Field);
    }

    [Fact]
    public async Task SaveAsync_ExistingLog_UpdatesIt()
    {
        var activity = await AddActivityAsync("Textbook");
        var log = NewLog(activity, Today, 30);
        await _service.SaveAsync(log, CancellationToken.None);

        log.Minutes = 45;
        log.Notes = "  Chapter 3  ";
        await _service.SaveAsync(log, CancellationToken.None);

        var saved = Assert.Single(await _service.GetLogsAsync(all: true, CancellationToken.None));
        Assert.Equal(45, saved.Minutes);
        Assert.Equal("Chapter 3", saved.Notes);
    }

    [Fact]
    public async Task GetLogsAsync_NotAll_ReturnsOnlyTheLast30DaysNewestFirst()
    {
        var activity = await AddActivityAsync("Textbook");
        await LogAsync(activity, Today.AddDays(-29), 10);
        await LogAsync(activity, Today, 20);
        await LogAsync(activity, Today.AddDays(-30), 30);

        var logs = await _service.GetLogsAsync(all: false, CancellationToken.None);

        Assert.Equal([Today, Today.AddDays(-29)], logs.Select(log => log.Date));
    }

    [Fact]
    public async Task DeleteAsync_ExistingLog_RemovesIt()
    {
        var activity = await AddActivityAsync("Textbook");
        var log = NewLog(activity, Today, 30);
        await _service.SaveAsync(log, CancellationToken.None);

        await _service.DeleteAsync(log.Id, CancellationToken.None);

        Assert.Empty(await _service.GetLogsAsync(all: true, CancellationToken.None));
    }

    private StudyService ServiceAt(DateTimeOffset now) =>
        new(_database, new UserClock(new FixedTimeProvider(now), _settingsService));

    private async Task SetGoalAsync(int minutes)
    {
        var settings = await _settingsService.GetAsync(CancellationToken.None);
        settings.WeeklyStudyGoalMinutes = minutes;
        await _settingsService.SaveAsync(settings, CancellationToken.None);
    }

    private async Task<StudyActivity> AddActivityAsync(string name)
    {
        await using var context = _database.CreateDbContext();
        var activity = new StudyActivity { Name = name, SortOrder = context.StudyActivities.Count() + 1 };
        context.StudyActivities.Add(activity);
        await context.SaveChangesAsync();
        return activity;
    }

    private async Task LogAsync(StudyActivity activity, DateOnly date, int minutes, StudyService? service = null)
    {
        var errors = await (service ?? _service).SaveAsync(NewLog(activity, date, minutes), CancellationToken.None);
        Assert.Empty(errors);
    }

    private static StudyLog NewLog(StudyActivity activity, DateOnly date, int minutes) =>
        new() { Date = date, Minutes = minutes, ActivityId = activity.Id };
}
