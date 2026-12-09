using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Settings;

public class AppSettings
{
    // A fixed key makes a second settings row impossible.
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000001");

    public Guid Id { get; set; } = SingletonId;

    public string TimeZoneId { get; set; } = "Europe/Lisbon";

    public Currency DisplayCurrency { get; set; } = Currency.EUR;

    public decimal PlanningRateEurJpy { get; set; } = 185m;

    public bool UseLiveRates { get; set; } = true;

    public DateOnly? DepartureDate { get; set; } = new DateOnly(2027, 3, 17);

    public DateOnly? ClassStartDate { get; set; } = new DateOnly(2027, 4, 5);

    public DateOnly? CourseEndDate { get; set; } = new DateOnly(2029, 3, 31);

    public int? WeeklyStudyGoalMinutes { get; set; }

    public int TermWeeklyHourLimit { get; set; } = 28;

    public int BreakWeeklyHourLimit { get; set; } = 40;

    public int BreakDailyHourLimit { get; set; } = 8;

    // No default, because the rules change every year.
    public Money? IncomeTaxThreshold { get; set; }
}
