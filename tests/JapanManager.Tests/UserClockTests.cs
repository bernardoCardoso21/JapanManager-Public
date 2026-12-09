using System.Globalization;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Services;

namespace JapanManager.Tests;

public sealed class UserClockTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Theory]
    [InlineData("2027-04-01T15:30:00Z", "Europe/Lisbon", "2027-04-01")]
    [InlineData("2027-04-01T15:30:00Z", "Asia/Tokyo", "2027-04-02")]
    // Lisbon is UTC+0 before daylight saving starts on 28 Mar 2027 and UTC+1 after it.
    [InlineData("2027-03-27T23:30:00Z", "Europe/Lisbon", "2027-03-27")]
    [InlineData("2027-03-28T00:30:00Z", "Europe/Lisbon", "2027-03-28")]
    [InlineData("2027-03-28T22:30:00Z", "Europe/Lisbon", "2027-03-28")]
    [InlineData("2027-03-28T23:30:00Z", "Europe/Lisbon", "2027-03-29")]
    public async Task GetTodayAsync_UsesTimeZoneFromSettings(string utcNow, string timeZoneId, string expected)
    {
        var settings = new SettingsService(_database);
        await settings.SaveAsync(new AppSettings { TimeZoneId = timeZoneId }, CancellationToken.None);
        var clock = CreateClock(settings, utcNow);

        var today = await clock.GetTodayAsync(CancellationToken.None);

        Assert.Equal(DateOnly.Parse(expected, CultureInfo.InvariantCulture), today);
    }

    [Fact]
    public async Task GetTodayAsync_TimeZoneChanged_ReturnsNewDate()
    {
        var settings = new SettingsService(_database);
        var clock = CreateClock(settings, "2027-04-01T15:30:00Z");
        var before = await clock.GetTodayAsync(CancellationToken.None);

        await settings.SaveAsync(new AppSettings { TimeZoneId = "Asia/Tokyo" }, CancellationToken.None);
        var after = await clock.GetTodayAsync(CancellationToken.None);

        Assert.Equal(new DateOnly(2027, 4, 1), before);
        Assert.Equal(new DateOnly(2027, 4, 2), after);
    }

    private static UserClock CreateClock(SettingsService settings, string utcNow) =>
        new(new FixedTimeProvider(DateTimeOffset.Parse(utcNow, CultureInfo.InvariantCulture)), settings);
}
