using JapanManager.Web.Features.Settings;

namespace JapanManager.Web.Services;

public class UserClock(TimeProvider timeProvider, SettingsService settingsService)
{
    public Task<DateOnly> GetTodayAsync(CancellationToken cancellationToken) =>
        ToDateAsync(timeProvider.GetUtcNow(), cancellationToken);

    public async Task<DateOnly> ToDateAsync(DateTimeOffset timestamp, CancellationToken cancellationToken)
    {
        var settings = await settingsService.GetAsync(cancellationToken);
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timestamp, timeZone).DateTime);
    }
}
