using JapanManager.Web.Features.Settings;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Tests;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly SettingsService _service;

    public SettingsServiceTests() => _service = new SettingsService(_database);

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task GetAsync_NoRow_CreatesDefaults()
    {
        var settings = await _service.GetAsync(CancellationToken.None);

        Assert.Equal("Europe/Lisbon", settings.TimeZoneId);
        Assert.Equal(Currency.EUR, settings.DisplayCurrency);
        Assert.Equal(185m, settings.PlanningRateEurJpy);
        Assert.True(settings.UseLiveRates);
        Assert.Equal(new DateOnly(2027, 3, 17), settings.DepartureDate);
        Assert.Equal(new DateOnly(2027, 4, 5), settings.ClassStartDate);
        Assert.Equal(new DateOnly(2029, 3, 31), settings.CourseEndDate);
    }

    [Fact]
    public async Task GetAsync_ReadTwice_CreatesOneRow()
    {
        await _service.GetAsync(CancellationToken.None);
        await _service.GetAsync(CancellationToken.None);

        await using var context = _database.CreateDbContext();
        Assert.Equal(1, await context.Settings.CountAsync());
    }

    [Fact]
    public async Task SaveAsync_ValidSettings_PersistsValues()
    {
        var settings = await _service.GetAsync(CancellationToken.None);
        settings.TimeZoneId = "Asia/Tokyo";
        settings.PlanningRateEurJpy = 172.123456789m;
        settings.CourseEndDate = null;

        var errors = await _service.SaveAsync(settings, CancellationToken.None);

        Assert.Empty(errors);
        var saved = await _service.GetAsync(CancellationToken.None);
        Assert.Equal("Asia/Tokyo", saved.TimeZoneId);
        Assert.Equal(172.123456789m, saved.PlanningRateEurJpy);
        Assert.Null(saved.CourseEndDate);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(0, false)]
    [InlineData(-5, false)]
    [InlineData(1, true)]
    [InlineData(10080, true)]
    [InlineData(10081, false)]
    public async Task SaveAsync_WeeklyStudyGoal_MustBeWithinTheWeekWhenSet(int? minutes, bool valid)
    {
        var settings = await _service.GetAsync(CancellationToken.None);
        settings.WeeklyStudyGoalMinutes = minutes;

        var errors = await _service.SaveAsync(settings, CancellationToken.None);

        Assert.Equal(valid, errors.Count == 0);
        Assert.Equal(valid ? minutes : null, (await _service.GetAsync(CancellationToken.None)).WeeklyStudyGoalMinutes);
    }

    [Fact]
    public async Task SaveAsync_CurrencyChangedSinceLoad_KeepsNewCurrency()
    {
        var settings = await _service.GetAsync(CancellationToken.None);
        await _service.SaveDisplayCurrencyAsync(Currency.JPY, CancellationToken.None);

        settings.PlanningRateEurJpy = 170m;
        await _service.SaveAsync(settings, CancellationToken.None);

        var saved = await _service.GetAsync(CancellationToken.None);
        Assert.Equal(Currency.JPY, saved.DisplayCurrency);
        Assert.Equal(170m, saved.PlanningRateEurJpy);
    }

    [Fact]
    public async Task SaveAsync_NoRowYet_CreatesIt()
    {
        var errors = await _service.SaveAsync(new AppSettings { PlanningRateEurJpy = 170m }, CancellationToken.None);

        Assert.Empty(errors);
        Assert.Equal(170m, (await _service.GetAsync(CancellationToken.None)).PlanningRateEurJpy);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Europe/London")]
    public async Task SaveAsync_UnsupportedTimeZone_IsRejected(string timeZoneId)
    {
        await AssertRejectedAsync(settings => settings.TimeZoneId = timeZoneId, nameof(AppSettings.TimeZoneId));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-185)]
    public async Task SaveAsync_NonPositiveRate_IsRejected(int rate)
    {
        await AssertRejectedAsync(
            settings => settings.PlanningRateEurJpy = rate,
            nameof(AppSettings.PlanningRateEurJpy));
    }

    [Theory]
    [InlineData(0, 40, 8)]
    [InlineData(169, 40, 8)]
    [InlineData(28, 0, 8)]
    [InlineData(28, 169, 8)]
    [InlineData(28, 40, 0)]
    [InlineData(28, 40, 25)]
    public async Task SaveAsync_HourLimitOutOfRange_IsRejected(int term, int breakWeekly, int breakDaily)
    {
        var settings = await _service.GetAsync(CancellationToken.None);
        settings.TermWeeklyHourLimit = term;
        settings.BreakWeeklyHourLimit = breakWeekly;
        settings.BreakDailyHourLimit = breakDaily;

        var errors = await _service.SaveAsync(settings, CancellationToken.None);

        Assert.Single(errors);
    }

    [Fact]
    public async Task SaveAsync_HourLimits_PersistsValues()
    {
        var settings = await _service.GetAsync(CancellationToken.None);
        settings.TermWeeklyHourLimit = 20;
        settings.BreakWeeklyHourLimit = 168;
        settings.BreakDailyHourLimit = 24;
        settings.IncomeTaxThreshold = new Money(1_030_000m, Currency.JPY);

        var errors = await _service.SaveAsync(settings, CancellationToken.None);

        Assert.Empty(errors);
        var saved = await _service.GetAsync(CancellationToken.None);
        Assert.Equal((20, 168, 24), (saved.TermWeeklyHourLimit, saved.BreakWeeklyHourLimit, saved.BreakDailyHourLimit));
        Assert.Equal(new Money(1_030_000m, Currency.JPY), saved.IncomeTaxThreshold);
    }

    [Fact]
    public async Task GetAsync_NoRow_HasDefaultHourLimitsAndNoThreshold()
    {
        var settings = await _service.GetAsync(CancellationToken.None);

        Assert.Equal((28, 40, 8), (settings.TermWeeklyHourLimit, settings.BreakWeeklyHourLimit, settings.BreakDailyHourLimit));
        Assert.Null(settings.IncomeTaxThreshold);
    }

    [Fact]
    public async Task SaveAsync_ThresholdInEuro_IsRejected()
    {
        await AssertRejectedAsync(
            settings => settings.IncomeTaxThreshold = new Money(1_000m, Currency.EUR),
            nameof(AppSettings.IncomeTaxThreshold));
    }

    [Fact]
    public async Task SaveAsync_ZeroThreshold_IsRejected()
    {
        await AssertRejectedAsync(
            settings => settings.IncomeTaxThreshold = new Money(0m, Currency.JPY),
            nameof(AppSettings.IncomeTaxThreshold));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("1030000", true)]
    [InlineData("0", false)]
    [InlineData("1030000.5", false)]
    public void ValidateIncomeTaxThreshold_Amount_AcceptsWholePositiveYenOrEmpty(string? amount, bool valid)
    {
        var errors = SettingsService.ValidateIncomeTaxThreshold(amount is null ? null : decimal.Parse(amount));

        Assert.Equal(valid, errors.Count == 0);
    }

    [Fact]
    public async Task SaveAsync_ClassStartBeforeDeparture_IsRejected()
    {
        await AssertRejectedAsync(
            settings => settings.ClassStartDate = new DateOnly(2027, 3, 16),
            nameof(AppSettings.ClassStartDate));
    }

    [Fact]
    public async Task SaveAsync_CourseEndBeforeClassStart_IsRejected()
    {
        await AssertRejectedAsync(
            settings => settings.CourseEndDate = new DateOnly(2027, 4, 4),
            nameof(AppSettings.CourseEndDate));
    }

    [Fact]
    public async Task SaveAsync_DatesOnSameDay_IsAccepted()
    {
        var day = new DateOnly(2027, 4, 5);
        var settings = new AppSettings { DepartureDate = day, ClassStartDate = day, CourseEndDate = day };

        Assert.Empty(await _service.SaveAsync(settings, CancellationToken.None));
    }

    private async Task AssertRejectedAsync(Action<AppSettings> change, string field)
    {
        var settings = await _service.GetAsync(CancellationToken.None);
        change(settings);

        var errors = await _service.SaveAsync(settings, CancellationToken.None);

        Assert.Equal(field, Assert.Single(errors).Field);
        await using var context = _database.CreateDbContext();
        var stored = await context.Settings.SingleAsync();
        Assert.Equivalent(new AppSettings(), stored);
    }

    [Fact]
    public async Task SaveDisplayCurrencyAsync_NoRow_SavesCurrency()
    {
        await _service.SaveDisplayCurrencyAsync(Currency.JPY, CancellationToken.None);

        Assert.Equal(Currency.JPY, (await _service.GetAsync(CancellationToken.None)).DisplayCurrency);
    }

    [Fact]
    public async Task SaveDisplayCurrencyAsync_ExistingRow_KeepsOtherSettings()
    {
        var settings = await _service.GetAsync(CancellationToken.None);
        settings.PlanningRateEurJpy = 170m;
        await _service.SaveAsync(settings, CancellationToken.None);

        await _service.SaveDisplayCurrencyAsync(Currency.JPY, CancellationToken.None);

        var saved = await _service.GetAsync(CancellationToken.None);
        Assert.Equal(Currency.JPY, saved.DisplayCurrency);
        Assert.Equal(170m, saved.PlanningRateEurJpy);
    }
}
