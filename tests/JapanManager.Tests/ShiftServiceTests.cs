using JapanManager.Web.Features.Settings;
using JapanManager.Web.Features.WorkHours;
using JapanManager.Web.Services;

namespace JapanManager.Tests;

public sealed class ShiftServiceTests : IDisposable
{
    // Monday. Now is the Wednesday of this week.
    private static readonly DateOnly Monday = new(2027, 4, 12);
    private static readonly DateTimeOffset Now = new(2027, 4, 14, 3, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();
    private readonly JobService _jobService;
    private readonly BreakPeriodService _breakService;
    private readonly ShiftService _service;

    public ShiftServiceTests()
    {
        var settingsService = new SettingsService(_database);
        _jobService = new JobService(_database);
        _breakService = new BreakPeriodService(_database);
        _service = new ShiftService(_database, new UserClock(new FixedTimeProvider(Now), settingsService));
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task SaveAsync_NormalShift_SavesWithJobRate()
    {
        var job = await AddJobAsync("Konbini", 1_100m);

        var result = await SaveAsync(job, Monday, 9, 0, 17, 0, breakMinutes: 60);

        Assert.True(result.Saved);
        var week = await _service.GetWeekAsync(Monday, CancellationToken.None);
        var row = Assert.Single(week.Shifts);
        Assert.Equal(new Money(1_100m, Currency.JPY), row.Shift.HourlyRate);
        Assert.Equal(420, row.WorkedMinutes);
        Assert.Equal(new Money(7_700m, Currency.JPY), row.Pay);
        Assert.Equal(420, week.TotalMinutes);
    }

    [Fact]
    public async Task SaveAsync_NightShift_SavesAndEndsNextDay()
    {
        var job = await AddJobAsync("Izakaya");

        var result = await SaveAsync(job, Monday, 22, 0, 5, 0, breakMinutes: 30);

        Assert.True(result.Saved);
        var row = Assert.Single((await _service.GetWeekAsync(Monday, CancellationToken.None)).Shifts);
        Assert.True(row.EndsNextDay);
        Assert.Equal(390, row.WorkedMinutes);
    }

    [Fact]
    public async Task SaveAsync_EqualTimes_ReturnsError()
    {
        var job = await AddJobAsync("Konbini");

        var result = await SaveAsync(job, Monday, 9, 0, 9, 0);

        Assert.Contains(result.Errors, error => error.Field == nameof(ShiftInput.EndTime));
        Assert.Empty((await _service.GetWeekAsync(Monday, CancellationToken.None)).Shifts);
    }

    [Fact]
    public async Task SaveAsync_MissingTimes_ReturnsErrors()
    {
        var job = await AddJobAsync("Konbini");

        var result = await _service.SaveAsync(
            null,
            new ShiftInput { JobId = job, Date = Monday },
            confirmed: false,
            CancellationToken.None);

        Assert.Contains(result.Errors, error => error.Field == nameof(ShiftInput.StartTime));
        Assert.Contains(result.Errors, error => error.Field == nameof(ShiftInput.EndTime));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(240)]
    [InlineData(300)]
    public async Task SaveAsync_BreakNegativeOrNotShorterThanShift_ReturnsError(int breakMinutes)
    {
        var job = await AddJobAsync("Konbini");

        var result = await SaveAsync(job, Monday, 9, 0, 13, 0, breakMinutes);

        Assert.Contains(result.Errors, error => error.Field == nameof(ShiftInput.BreakMinutes));
    }

    [Fact]
    public async Task SaveAsync_UnknownJob_ReturnsError()
    {
        var result = await SaveAsync(Guid.CreateVersion7(), Monday, 9, 0, 13, 0);

        Assert.Contains(result.Errors, error => error.Field == nameof(ShiftInput.JobId));
    }

    [Fact]
    public async Task SaveAsync_NewShiftForInactiveJob_ReturnsError()
    {
        var job = await AddJobAsync("Konbini");
        await DeactivateAsync(job, "Konbini");

        var result = await SaveAsync(job, Monday, 9, 0, 13, 0);

        Assert.Contains(result.Errors, error => error.Field == nameof(ShiftInput.JobId));
        Assert.Empty((await _service.GetWeekAsync(Monday, CancellationToken.None)).Shifts);
    }

    [Fact]
    public async Task SaveAsync_EditShiftOfInactiveJob_Saves()
    {
        var job = await AddJobAsync("Konbini");
        await SaveAsync(job, Monday, 9, 0, 13, 0);
        var id = (await _service.GetWeekAsync(Monday, CancellationToken.None)).Shifts[0].Shift.Id;
        await DeactivateAsync(job, "Konbini");

        var result = await SaveAsync(job, Monday, 10, 0, 14, 0, id: id);

        Assert.True(result.Saved);
    }

    [Fact]
    public async Task SaveAsync_EditOfDeletedShift_ReturnsErrorAndDoesNotRecreate()
    {
        var job = await AddJobAsync("Konbini");
        await SaveAsync(job, Monday, 9, 0, 13, 0);
        var id = (await _service.GetWeekAsync(Monday, CancellationToken.None)).Shifts[0].Shift.Id;
        await _service.DeleteAsync(id, CancellationToken.None);

        var result = await SaveAsync(job, Monday, 10, 0, 14, 0, id: id);

        Assert.False(result.Saved);
        Assert.NotEmpty(result.Errors);
        Assert.Empty((await _service.GetWeekAsync(Monday, CancellationToken.None)).Shifts);
    }

    [Theory]
    [InlineData(1, 1, 3, 9, 13)]
    [InlineData(1999, 12, 31, 9, 13)]
    [InlineData(2100, 1, 1, 9, 13)]
    [InlineData(9999, 12, 31, 22, 2)]
    public async Task SaveAsync_DateOutOfRange_ReturnsError(int year, int month, int day, int startHour, int endHour)
    {
        var job = await AddJobAsync("Konbini");

        var result = await SaveAsync(job, new DateOnly(year, month, day), startHour, 0, endHour, 0);

        Assert.Contains(result.Errors, error => error.Field == nameof(ShiftInput.Date));
    }

    [Fact]
    public async Task SaveAsync_OverlapsSaturdayShiftWhenBreakEmptiesSunday_ReturnsError()
    {
        var konbini = await AddJobAsync("Konbini");
        var izakaya = await AddJobAsync("Izakaya");
        await SaveAsync(konbini, Monday.AddDays(5), 23, 30, 23, 15);

        var result = await SaveAsync(izakaya, Monday.AddDays(6), 23, 0, 1, 0, breakMinutes: 60);

        Assert.Contains(result.Errors, error => error.Field == nameof(ShiftInput.StartTime));
    }

    [Fact]
    public async Task SaveAsync_OverlapsMondayShiftWhenBreakEmptiesMonday_ReturnsError()
    {
        var konbini = await AddJobAsync("Konbini");
        var izakaya = await AddJobAsync("Izakaya");
        await SaveAsync(konbini, Monday.AddDays(7), 0, 30, 2, 0);

        var result = await SaveAsync(izakaya, Monday.AddDays(6), 23, 0, 2, 0, breakMinutes: 120);

        Assert.Contains(result.Errors, error => error.Field == nameof(ShiftInput.StartTime));
    }

    [Fact]
    public async Task SaveAsync_OverlapsShiftOfOtherJob_ReturnsError()
    {
        var konbini = await AddJobAsync("Konbini");
        var izakaya = await AddJobAsync("Izakaya");
        await SaveAsync(konbini, Monday, 9, 0, 13, 0);

        var result = await SaveAsync(izakaya, Monday, 12, 0, 15, 0);

        Assert.Contains(result.Errors, error => error.Field == nameof(ShiftInput.StartTime));
    }

    [Fact]
    public async Task SaveAsync_OverlapsNightShiftAfterMidnight_ReturnsError()
    {
        var konbini = await AddJobAsync("Konbini");
        var izakaya = await AddJobAsync("Izakaya");
        await SaveAsync(izakaya, Monday, 22, 0, 3, 0);

        var result = await SaveAsync(konbini, Monday.AddDays(1), 2, 0, 6, 0);

        Assert.Contains(result.Errors, error => error.Field == nameof(ShiftInput.StartTime));
    }

    [Fact]
    public async Task SaveAsync_ShiftsTouching_Saves()
    {
        var job = await AddJobAsync("Konbini");
        await SaveAsync(job, Monday, 9, 0, 13, 0);

        var result = await SaveAsync(job, Monday, 13, 0, 17, 0);

        Assert.True(result.Saved);
    }

    [Fact]
    public async Task SaveAsync_EditOwnTimes_DoesNotOverlapItself()
    {
        var job = await AddJobAsync("Konbini");
        await SaveAsync(job, Monday, 9, 0, 13, 0);
        var id = (await _service.GetWeekAsync(Monday, CancellationToken.None)).Shifts[0].Shift.Id;

        var result = await SaveAsync(job, Monday, 10, 0, 14, 0, id: id);

        Assert.True(result.Saved);
        var row = Assert.Single((await _service.GetWeekAsync(Monday, CancellationToken.None)).Shifts);
        Assert.Equal(new TimeOnly(10, 0), row.Shift.StartTime);
    }

    [Fact]
    public async Task SaveAsync_TwoJobsOverTwentyEightHours_WarnsAndDoesNotSave()
    {
        var konbini = await AddJobAsync("Konbini");
        var izakaya = await AddJobAsync("Izakaya");
        await AddHoursAsync(konbini, Monday, 3, 8);

        var result = await SaveAsync(izakaya, Monday.AddDays(4), 9, 0, 14, 0);

        var warning = Assert.Single(result.Warnings);
        Assert.Equal(new LimitWarning(LimitKind.Weekly, Monday, 28, 29 * 60, IsBreak: false), warning);
        Assert.False(result.Saved);
        Assert.Equal(24 * 60, (await _service.GetWeekAsync(Monday, CancellationToken.None)).TotalMinutes);
    }

    [Fact]
    public async Task SaveAsync_Confirmed_SavesOverTheLimit()
    {
        var job = await AddJobAsync("Konbini");
        await AddHoursAsync(job, Monday, 3, 8);

        var result = await SaveAsync(job, Monday.AddDays(4), 9, 0, 14, 0, confirmed: true);

        Assert.True(result.Saved);
        var week = await _service.GetWeekAsync(Monday, CancellationToken.None);
        Assert.Equal(29 * 60, week.TotalMinutes);
        Assert.Equal(LimitStatus.Over, week.Status);
    }

    [Fact]
    public async Task SaveAsync_EightyPercent_SavesAndWeekIsNear()
    {
        var job = await AddJobAsync("Konbini");
        await AddHoursAsync(job, Monday, 2, 8);

        var result = await SaveAsync(job, Monday.AddDays(2), 9, 0, 15, 24);

        Assert.True(result.Saved);
        var week = await _service.GetWeekAsync(Monday, CancellationToken.None);
        Assert.Equal(1344, week.TotalMinutes);
        Assert.Equal(LimitStatus.Near, week.Status);
    }

    [Fact]
    public async Task SaveAsync_ExactlyTwentyEightHours_SavesWithoutWarning()
    {
        var job = await AddJobAsync("Konbini");
        await AddHoursAsync(job, Monday, 3, 8);

        var result = await SaveAsync(job, Monday.AddDays(4), 9, 0, 13, 0);

        Assert.True(result.Saved);
        Assert.Equal(LimitStatus.Reached, (await _service.GetWeekAsync(Monday, CancellationToken.None)).Status);
    }

    [Fact]
    public async Task SaveAsync_TwentyEightHoursPlusOneMinute_Warns()
    {
        var job = await AddJobAsync("Konbini");
        await AddHoursAsync(job, Monday, 3, 8);

        var result = await SaveAsync(job, Monday.AddDays(4), 9, 0, 13, 1);

        Assert.Equal(1681, Assert.Single(result.Warnings).TotalMinutes);
    }

    [Fact]
    public async Task SaveAsync_EditShiftInFullWeek_ExcludesOldVersion()
    {
        var job = await AddJobAsync("Konbini");
        await AddHoursAsync(job, Monday, 3, 8);
        await SaveAsync(job, Monday.AddDays(4), 9, 0, 13, 0);
        var shift = (await _service.GetWeekAsync(Monday, CancellationToken.None)).Shifts
            .Single(row => row.Shift.Date == Monday.AddDays(4)).Shift;

        var result = await SaveAsync(job, Monday.AddDays(4), 10, 0, 14, 0, id: shift.Id);

        Assert.True(result.Saved);
    }

    [Fact]
    public async Task SaveAsync_ShortenShiftInWeekOverLimit_SavesWithoutWarning()
    {
        var job = await AddJobAsync("Konbini");
        await AddHoursAsync(job, Monday, 3, 8);
        await SaveAsync(job, Monday.AddDays(4), 9, 0, 17, 0, confirmed: true);
        var shift = (await _service.GetWeekAsync(Monday, CancellationToken.None)).Shifts
            .Single(row => row.Shift.Date == Monday.AddDays(4)).Shift;

        var result = await SaveAsync(job, Monday.AddDays(4), 9, 0, 15, 0, id: shift.Id);

        Assert.True(result.Saved);
        Assert.Equal(30 * 60, (await _service.GetWeekAsync(Monday, CancellationToken.None)).TotalMinutes);
    }

    [Fact]
    public async Task SaveAsync_LengthenShiftInWeekOverLimit_Warns()
    {
        var job = await AddJobAsync("Konbini");
        await AddHoursAsync(job, Monday, 3, 8);
        await SaveAsync(job, Monday.AddDays(4), 9, 0, 15, 0, confirmed: true);
        var shift = (await _service.GetWeekAsync(Monday, CancellationToken.None)).Shifts
            .Single(row => row.Shift.Date == Monday.AddDays(4)).Shift;

        var result = await SaveAsync(job, Monday.AddDays(4), 9, 0, 16, 0, id: shift.Id);

        Assert.Equal(31 * 60, Assert.Single(result.Warnings).TotalMinutes);
    }

    [Fact]
    public async Task SaveAsync_NightShiftOverSundayMidnight_ChecksBothWeeks()
    {
        var job = await AddJobAsync("Konbini");
        var nextMonday = Monday.AddDays(7);
        await AddHoursAsync(job, nextMonday, 3, 8);
        await SaveAsync(job, nextMonday.AddDays(3), 9, 0, 13, 0);

        var result = await SaveAsync(job, Monday.AddDays(6), 22, 0, 2, 0);

        var warning = Assert.Single(result.Warnings);
        Assert.Equal(nextMonday, warning.Start);
        Assert.Equal(28 * 60 + 120, warning.TotalMinutes);
    }

    [Fact]
    public async Task SaveAsync_WeekInsideBreak_UsesBreakLimit()
    {
        var job = await AddJobAsync("Konbini");
        await AddBreakAsync(Monday.AddDays(-7), Monday.AddDays(13));
        await AddHoursAsync(job, Monday, 4, 8);

        var result = await SaveAsync(job, Monday.AddDays(4), 9, 0, 13, 0);

        Assert.True(result.Saved);
        var week = await _service.GetWeekAsync(Monday, CancellationToken.None);
        Assert.True(week.IsBreakWeek);
        Assert.Equal(40, week.LimitHours);
        Assert.Equal(36 * 60, week.TotalMinutes);
        Assert.Equal(LimitStatus.Near, week.Status);
    }

    [Fact]
    public async Task SaveAsync_WeekPartlyInsideBreak_UsesTermLimit()
    {
        var job = await AddJobAsync("Konbini");
        await AddBreakAsync(Monday.AddDays(2), Monday.AddDays(20));
        await AddHoursAsync(job, Monday, 3, 8);

        var result = await SaveAsync(job, Monday.AddDays(4), 9, 0, 14, 0);

        Assert.Equal(28, Assert.Single(result.Warnings).LimitHours);
        var week = await _service.GetWeekAsync(Monday, CancellationToken.None);
        Assert.False(week.IsBreakWeek);
        Assert.Equal(5, week.BreakDays);
    }

    [Fact]
    public async Task SaveAsync_EightHoursOnBreakDay_SavesWithoutWarning()
    {
        var job = await AddJobAsync("Konbini");
        await AddBreakAsync(Monday, Monday.AddDays(6));

        var result = await SaveAsync(job, Monday, 9, 0, 17, 0);

        Assert.True(result.Saved);
        var day = Assert.Single((await _service.GetWeekAsync(Monday, CancellationToken.None)).BreakDayLimits);
        Assert.Equal(LimitStatus.Reached, day.Status);
    }

    [Fact]
    public async Task SaveAsync_OverEightHoursOnBreakDay_WarnsDailyLimit()
    {
        var job = await AddJobAsync("Konbini");
        await AddBreakAsync(Monday, Monday.AddDays(6));

        var result = await SaveAsync(job, Monday, 9, 0, 17, 1);

        Assert.Equal(
            new LimitWarning(LimitKind.Daily, Monday, 8, 481, IsBreak: true),
            Assert.Single(result.Warnings));
    }

    [Fact]
    public async Task SaveAsync_OverEightHoursOutsideBreak_SavesWithoutWarning()
    {
        var job = await AddJobAsync("Konbini");

        var result = await SaveAsync(job, Monday, 9, 0, 19, 0);

        Assert.True(result.Saved);
        Assert.Empty((await _service.GetWeekAsync(Monday, CancellationToken.None)).BreakDayLimits);
    }

    [Fact]
    public async Task SaveAsync_NightShiftIntoBreakFirstDay_WarnsOnlyForBreakDay()
    {
        var job = await AddJobAsync("Konbini");
        await AddBreakAsync(Monday.AddDays(1), Monday.AddDays(10));

        // 9 hours on Monday, outside the break, and 9 hours on Tuesday, its first day.
        var result = await SaveAsync(job, Monday, 15, 0, 9, 0);

        var warning = Assert.Single(result.Warnings);
        Assert.Equal(new LimitWarning(LimitKind.Daily, Monday.AddDays(1), 8, 540, IsBreak: true), warning);
    }

    [Fact]
    public async Task SaveAsync_JobRateChanged_PastShiftKeepsItsRate()
    {
        var job = await AddJobAsync("Konbini", 1_000m);
        await SaveAsync(job, Monday, 9, 0, 13, 0);
        await _jobService.SaveAsync(job, new JobInput { Name = "Konbini", HourlyRate = 1_200m }, CancellationToken.None);

        await SaveAsync(job, Monday.AddDays(1), 9, 0, 13, 0);

        var rows = (await _service.GetWeekAsync(Monday, CancellationToken.None)).Shifts.OrderBy(row => row.Shift.Date).ToList();
        Assert.Equal(new Money(4_000m, Currency.JPY), rows[0].Pay);
        Assert.Equal(new Money(4_800m, Currency.JPY), rows[1].Pay);
    }

    [Fact]
    public async Task SaveAsync_EditPastShiftAfterRaise_KeepsItsRate()
    {
        var job = await AddJobAsync("Konbini", 1_000m);
        await SaveAsync(job, Monday, 9, 0, 13, 0);
        var id = (await _service.GetWeekAsync(Monday, CancellationToken.None)).Shifts[0].Shift.Id;
        await _jobService.SaveAsync(job, new JobInput { Name = "Konbini", HourlyRate = 1_200m }, CancellationToken.None);

        await SaveAsync(job, Monday, 9, 0, 14, 0, id: id);

        Assert.Equal(new Money(5_000m, Currency.JPY), (await _service.GetWeekAsync(Monday, CancellationToken.None)).Shifts[0].Pay);
    }

    [Fact]
    public async Task SaveAsync_EditToOtherJob_CopiesNewJobRate()
    {
        var konbini = await AddJobAsync("Konbini", 1_000m);
        var izakaya = await AddJobAsync("Izakaya", 1_300m);
        await SaveAsync(konbini, Monday, 9, 0, 13, 0);
        var id = (await _service.GetWeekAsync(Monday, CancellationToken.None)).Shifts[0].Shift.Id;

        await SaveAsync(izakaya, Monday, 9, 0, 13, 0, id: id);

        Assert.Equal(new Money(5_200m, Currency.JPY), (await _service.GetWeekAsync(Monday, CancellationToken.None)).Shifts[0].Pay);
    }

    [Fact]
    public async Task GetWeekAsync_NightShiftFromPreviousSunday_CountsMinutesAfterMidnight()
    {
        var job = await AddJobAsync("Konbini");
        await SaveAsync(job, Monday.AddDays(-1), 22, 0, 3, 0);

        var week = await _service.GetWeekAsync(Monday, CancellationToken.None);
        var previous = await _service.GetWeekAsync(Monday.AddDays(-7), CancellationToken.None);

        Assert.Equal(180, week.TotalMinutes);
        Assert.Single(week.Shifts);
        Assert.Equal(120, previous.TotalMinutes);
    }

    [Fact]
    public async Task GetWeekAsync_NotAMonday_UsesTheWeekOfTheDate()
    {
        var job = await AddJobAsync("Konbini");
        await SaveAsync(job, Monday, 9, 0, 13, 0);

        var week = await _service.GetWeekAsync(Monday.AddDays(3), CancellationToken.None);

        Assert.Equal(Monday, week.WeekStart);
        Assert.Equal(240, week.TotalMinutes);
    }

    [Fact]
    public async Task GetIncomeAsync_ShiftsAcrossMonthAndYearEnds_UseStartDate()
    {
        var job = await AddJobAsync("Konbini", 1_000m);
        await SaveAsync(job, new DateOnly(2027, 1, 31), 22, 0, 2, 0);
        await SaveAsync(job, new DateOnly(2027, 2, 1), 9, 0, 10, 0);
        await SaveAsync(job, new DateOnly(2027, 12, 31), 22, 0, 2, 0);
        await SaveAsync(job, new DateOnly(2028, 1, 1), 9, 0, 13, 0);

        var income = await _service.GetIncomeAsync(2027, CancellationToken.None);

        Assert.Equal(12, income.Months.Count);
        Assert.Equal(new Money(4_000m, Currency.JPY), income.Months[0].Gross);
        Assert.Equal(new Money(1_000m, Currency.JPY), income.Months[1].Gross);
        Assert.Equal(new Money(4_000m, Currency.JPY), income.Months[11].Gross);
        Assert.Equal(new Money(9_000m, Currency.JPY), income.Total);
        Assert.Null(income.Threshold);
    }

    [Fact]
    public async Task GetIncomeAsync_RoundsEachShift()
    {
        var job = await AddJobAsync("Konbini", 1_050m);
        await SaveAsync(job, Monday, 9, 0, 9, 1);
        await SaveAsync(job, Monday, 10, 0, 10, 1);

        var income = await _service.GetIncomeAsync(Monday.Year, CancellationToken.None);

        Assert.Equal(new Money(36m, Currency.JPY), income.Total);
    }

    [Fact]
    public async Task GetIncomeAsync_ThresholdSet_ReturnsThreshold()
    {
        await using (var context = _database.CreateDbContext())
        {
            context.Settings.Add(new AppSettings { IncomeTaxThreshold = new Money(1_030_000m, Currency.JPY) });
            await context.SaveChangesAsync();
        }

        var income = await _service.GetIncomeAsync(2027, CancellationToken.None);

        Assert.Equal(new Money(1_030_000m, Currency.JPY), income.Threshold);
    }

    [Theory]
    [InlineData(10_000, 16_000, 62, false)]
    [InlineData(10_000, 8_000, 100, true)]
    [InlineData(10_000, 10_000, 100, false)]
    public async Task GetIncomeAsync_ThresholdSet_ReturnsShareAndWhetherAbove(
        int rate,
        int threshold,
        int percentage,
        bool above)
    {
        await using (var context = _database.CreateDbContext())
        {
            context.Settings.Add(new AppSettings { IncomeTaxThreshold = new Money(threshold, Currency.JPY) });
            await context.SaveChangesAsync();
        }

        var job = await AddJobAsync("Konbini", rate);
        await SaveAsync(job, Monday, 9, 0, 10, 0);

        var income = await _service.GetIncomeAsync(Monday.Year, CancellationToken.None);

        Assert.Equal(percentage, income.ThresholdPercentage);
        Assert.Equal(above, income.IsAboveThreshold);
    }

    [Fact]
    public async Task GetIncomeAsync_NoThreshold_HasNoShare()
    {
        var income = await _service.GetIncomeAsync(2027, CancellationToken.None);

        Assert.Null(income.ThresholdPercentage);
        Assert.False(income.IsAboveThreshold);
    }

    [Fact]
    public async Task GetCardAsync_NoJobs_HasJobsIsFalse()
    {
        var card = await _service.GetCardAsync(CancellationToken.None);

        Assert.False(card.HasJobs);
    }

    [Fact]
    public async Task GetCardAsync_WithShifts_ReturnsThisWeek()
    {
        var job = await AddJobAsync("Konbini");
        await SaveAsync(job, Monday, 9, 0, 13, 0);

        var card = await _service.GetCardAsync(CancellationToken.None);

        Assert.True(card.HasJobs);
        Assert.Equal(Monday, card.Week.WeekStart);
        Assert.Equal(240, card.Week.TotalMinutes);
    }

    [Fact]
    public async Task DeleteAsync_ExistingShift_RemovesIt()
    {
        var job = await AddJobAsync("Konbini");
        await SaveAsync(job, Monday, 9, 0, 13, 0);
        var id = (await _service.GetWeekAsync(Monday, CancellationToken.None)).Shifts[0].Shift.Id;

        await _service.DeleteAsync(id, CancellationToken.None);

        Assert.Null(await _service.FindAsync(id, CancellationToken.None));
    }

    private async Task<Guid> AddJobAsync(string name, decimal rate = 1_000m)
    {
        var errors = await _jobService.SaveAsync(
            null,
            new JobInput { Name = name, HourlyRate = rate },
            CancellationToken.None);
        Assert.Empty(errors);
        return (await _jobService.GetAllAsync(CancellationToken.None)).Single(job => job.Name == name).Id;
    }

    private async Task DeactivateAsync(Guid job, string name)
    {
        var errors = await _jobService.SaveAsync(
            job,
            new JobInput { Name = name, HourlyRate = 1_000m, Active = false },
            CancellationToken.None);
        Assert.Empty(errors);
    }

    private async Task AddBreakAsync(DateOnly start, DateOnly end)
    {
        var errors = await _breakService.AddAsync(
            new BreakPeriodInput { Name = "Spring break", StartDate = start, EndDate = end },
            CancellationToken.None);
        Assert.Empty(errors);
    }

    // Adds one shift of the given hours, from 09:00, on each of the first days of the week.
    private async Task AddHoursAsync(Guid job, DateOnly weekStart, int days, int hours)
    {
        for (var day = 0; day < days; day++)
        {
            var result = await SaveAsync(job, weekStart.AddDays(day), 9, 0, 9 + hours, 0);
            Assert.True(result.Saved);
        }
    }

    private Task<ShiftSaveResult> SaveAsync(
        Guid job,
        DateOnly date,
        int startHour,
        int startMinute,
        int endHour,
        int endMinute,
        int breakMinutes = 0,
        Guid? id = null,
        bool confirmed = false) =>
        _service.SaveAsync(
            id,
            new ShiftInput
            {
                JobId = job,
                Date = date,
                StartTime = new TimeOnly(startHour, startMinute),
                EndTime = new TimeOnly(endHour, endMinute),
                BreakMinutes = breakMinutes,
            },
            confirmed,
            CancellationToken.None);
}
