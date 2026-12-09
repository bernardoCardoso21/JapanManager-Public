namespace JapanManager.Web.Services;

public static class DateOnlyExtensions
{
    public static DateOnly FirstOfMonth(this DateOnly date) => new(date.Year, date.Month, 1);

    // Weeks run from Monday to Sunday.
    public static DateOnly WeekStart(this DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
}
