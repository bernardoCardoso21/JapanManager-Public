using System.Globalization;

namespace JapanManager.Web.Features.WorkHours;

public static class WorkLabels
{
    public const string Disclaimer =
        "Limits are set in Settings and may change. Check the rules with the Immigration Services Agency.";

    public static string Hours(int minutes) =>
        minutes % 60 == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{minutes / 60} h")
            : string.Create(CultureInfo.InvariantCulture, $"{minutes / 60} h {minutes % 60:00} min");

    public static string Date(DateOnly date) => date.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture);

    public static string Time(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string Month(int year, int month) =>
        new DateOnly(year, month, 1).ToString("MMMM", CultureInfo.InvariantCulture);

    public static string Status(LimitStatus status) => status switch
    {
        LimitStatus.Near => "Close to the limit",
        LimitStatus.Reached => "Limit reached",
        LimitStatus.Over => "Over the limit",
        _ => "Within the limit",
    };

    public static string BadgeClass(LimitStatus status) => status switch
    {
        LimitStatus.Near => "text-bg-warning",
        LimitStatus.Reached or LimitStatus.Over => "text-bg-danger",
        _ => "text-bg-success",
    };

    public static string BarClass(LimitStatus status) => status switch
    {
        LimitStatus.Near => "bg-warning",
        LimitStatus.Reached or LimitStatus.Over => "bg-danger",
        _ => "bg-success",
    };

    // The bar stops at 100%; the text gives the real total.
    public static int BarPercentage(int minutes, int limitHours) =>
        limitHours <= 0 ? 100 : Math.Min(100, minutes * 100 / (limitHours * 60));

    public static string Warning(LimitWarning warning) => warning.Kind == LimitKind.Weekly
        ? $"Week of {Date(warning.Start)}: {Hours(warning.TotalMinutes)}, over the "
          + $"{(warning.IsBreak ? "break" : "term")} limit of {warning.LimitHours} h per week."
        : $"{Date(warning.Start)}: {Hours(warning.TotalMinutes)}, over the break limit of {warning.LimitHours} h per day.";
}
