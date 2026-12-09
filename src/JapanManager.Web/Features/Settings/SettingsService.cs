using JapanManager.Web.Data;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.Settings;

public class SettingsService(IDbContextFactory<AppDbContext> contextFactory)
{
    private const int MinutesPerWeek = 7 * 24 * 60;
    private const int HoursPerWeek = 7 * 24;
    private const int HoursPerDay = 24;

    public static readonly IReadOnlyList<string> TimeZoneIds = ["Europe/Lisbon", "Asia/Tokyo"];

    public async Task<AppSettings> GetAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var existing = await context.Settings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var created = new AppSettings();
        context.Settings.Add(created);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return created;
        }
        catch (DbUpdateException)
        {
            // Another circuit may have created the row between the read and the insert.
            var winner = await context.Settings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
            if (winner is null)
            {
                throw;
            }

            return winner;
        }
    }

    public async Task<IReadOnlyList<ValidationError>> SaveAsync(
        AppSettings settings,
        CancellationToken cancellationToken)
    {
        var errors = Validate(settings);
        if (errors.Count > 0)
        {
            return errors;
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (await context.Settings.AnyAsync(cancellationToken))
        {
            context.Settings.Update(settings);

            // Only SaveDisplayCurrencyAsync changes it. These settings may have been loaded before the last change.
            context.Entry(settings).Property(saved => saved.DisplayCurrency).IsModified = false;
        }
        else
        {
            context.Settings.Add(settings);
        }

        await context.SaveChangesAsync(cancellationToken);
        return errors;
    }

    public async Task SaveDisplayCurrencyAsync(Currency currency, CancellationToken cancellationToken)
    {
        // Creates the row if it doesn't exist yet.
        await GetAsync(cancellationToken);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context.Settings.ExecuteUpdateAsync(
            setters => setters.SetProperty(settings => settings.DisplayCurrency, currency),
            cancellationToken);
    }

    // The form enters a plain number, which must be checked before it can become a Money.
    public static IReadOnlyList<ValidationError> ValidateIncomeTaxThreshold(decimal? amount) =>
        amount is null
            ? []
            : ExpenseService.ValidateAmount(amount, Currency.JPY, nameof(AppSettings.IncomeTaxThreshold)).ToList();

    public static List<ValidationError> Validate(AppSettings settings)
    {
        var errors = new List<ValidationError>();

        if (!TimeZoneIds.Contains(settings.TimeZoneId))
        {
            errors.Add(new(nameof(AppSettings.TimeZoneId), "Choose Europe/Lisbon or Asia/Tokyo."));
        }

        if (settings.PlanningRateEurJpy <= 0)
        {
            errors.Add(new(nameof(AppSettings.PlanningRateEurJpy), "The planning rate must be greater than 0."));
        }

        if (settings.ClassStartDate < settings.DepartureDate)
        {
            errors.Add(new(nameof(AppSettings.ClassStartDate), "Class start can't be before departure."));
        }

        if (settings.CourseEndDate < settings.ClassStartDate)
        {
            errors.Add(new(nameof(AppSettings.CourseEndDate), "Course end can't be before class start."));
        }

        if (settings.WeeklyStudyGoalMinutes is < 1 or > MinutesPerWeek)
        {
            errors.Add(new(
                nameof(AppSettings.WeeklyStudyGoalMinutes),
                $"The weekly goal must be from 1 to {MinutesPerWeek:N0} minutes, or empty."));
        }

        if (settings.TermWeeklyHourLimit is < 1 or > HoursPerWeek)
        {
            errors.Add(new(nameof(AppSettings.TermWeeklyHourLimit), $"The limit must be from 1 to {HoursPerWeek} hours."));
        }

        if (settings.BreakWeeklyHourLimit is < 1 or > HoursPerWeek)
        {
            errors.Add(new(nameof(AppSettings.BreakWeeklyHourLimit), $"The limit must be from 1 to {HoursPerWeek} hours."));
        }

        if (settings.BreakDailyHourLimit is < 1 or > HoursPerDay)
        {
            errors.Add(new(nameof(AppSettings.BreakDailyHourLimit), $"The limit must be from 1 to {HoursPerDay} hours."));
        }

        if (settings.IncomeTaxThreshold is { } threshold && (threshold.Currency != Currency.JPY || threshold.Amount <= 0))
        {
            errors.Add(new(nameof(AppSettings.IncomeTaxThreshold), "The threshold must be a yen amount greater than 0."));
        }

        return errors;
    }
}
