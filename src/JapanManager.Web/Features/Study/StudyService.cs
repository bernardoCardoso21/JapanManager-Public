using JapanManager.Web.Data;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.Study;

public class StudyService(IDbContextFactory<AppDbContext> contextFactory, UserClock userClock)
{
    public const int ChartDays = 30;

    public const int MaxMinutes = 1440;

    // The current streak may end yesterday, because today isn't over and can still be logged.
    public static Streaks CalculateStreaks(IEnumerable<DateOnly> dates, DateOnly today)
    {
        var days = dates.Distinct().Order().ToList();
        if (days.Count == 0)
        {
            return new Streaks(0, 0);
        }

        var longest = 0;
        var run = 0;
        for (var i = 0; i < days.Count; i++)
        {
            run = i > 0 && days[i].DayNumber - days[i - 1].DayNumber == 1 ? run + 1 : 1;
            longest = Math.Max(longest, run);
        }

        var last = days[^1];
        var current = last.DayNumber >= today.DayNumber - 1 ? run : 0;
        return new Streaks(current, longest);
    }

    public static int? GoalPercentage(int minutes, int? goalMinutes) =>
        goalMinutes is > 0
            ? (int)decimal.Round(minutes * 100m / goalMinutes.Value, MidpointRounding.AwayFromZero)
            : null;

    public static List<ValidationError> Validate(StudyLog log, DateOnly today)
    {
        var errors = new List<ValidationError>();

        if (log.Minutes is < 1 or > MaxMinutes)
        {
            errors.Add(new(nameof(StudyLog.Minutes), $"Minutes must be from 1 to {MaxMinutes:N0}."));
        }

        if (log.Date > today)
        {
            errors.Add(new(nameof(StudyLog.Date), "The date can't be after today."));
        }

        return errors;
    }

    public async Task<StudySummary> GetSummaryAsync(CancellationToken cancellationToken)
    {
        var today = await userClock.GetTodayAsync(cancellationToken);
        var weekStart = today.WeekStart();
        var chartStart = today.AddDays(1 - ChartDays);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var settings = await context.Settings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var dates = await context.StudyLogs.Select(log => log.Date).Distinct().ToListAsync(cancellationToken);

        var weekMinutes = await context.StudyLogs
            .Where(log => log.Date >= weekStart && log.Date <= weekStart.AddDays(6))
            .SumAsync(log => log.Minutes, cancellationToken);

        var recent = await context.StudyLogs.AsNoTracking()
            .Include(log => log.Activity)
            .Where(log => log.Date >= chartStart && log.Date <= today)
            .ToListAsync(cancellationToken);

        var perDay = recent.GroupBy(log => log.Date).ToDictionary(group => group.Key, group => group.Sum(log => log.Minutes));
        var days = Enumerable.Range(0, ChartDays)
            .Select(offset => chartStart.AddDays(offset))
            .Select(date => new DayTotal(date, perDay.GetValueOrDefault(date)))
            .ToList();

        var activities = recent
            .GroupBy(log => log.ActivityId)
            .Select(group => (group.First().Activity!, Minutes: group.Sum(log => log.Minutes)))
            .OrderBy(total => total.Item1.SortOrder)
            .Select(total => new ActivityTotal(total.Item1.Name, total.Minutes))
            .ToList();

        return new StudySummary(
            today,
            CalculateStreaks(dates, today),
            weekMinutes,
            settings?.WeeklyStudyGoalMinutes,
            days,
            activities);
    }

    public async Task<IReadOnlyList<StudyLog>> GetLogsAsync(bool all, CancellationToken cancellationToken)
    {
        var today = await userClock.GetTodayAsync(cancellationToken);
        var from = today.AddDays(1 - ChartDays);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.StudyLogs.AsNoTracking()
            .Include(log => log.Activity)
            .Where(log => all || log.Date >= from)
            .OrderByDescending(log => log.Date)
            .ThenByDescending(log => log.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<StudyLog?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.StudyLogs.AsNoTracking().SingleOrDefaultAsync(log => log.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<ValidationError>> SaveAsync(StudyLog log, CancellationToken cancellationToken)
    {
        var today = await userClock.GetTodayAsync(cancellationToken);
        var errors = Validate(log, today);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (!await context.StudyActivities.AnyAsync(activity => activity.Id == log.ActivityId, cancellationToken))
        {
            errors.Add(new(nameof(StudyLog.ActivityId), "Choose an activity."));
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        log.Notes = string.IsNullOrWhiteSpace(log.Notes) ? null : log.Notes.Trim();
        log.Activity = null;

        if (await context.StudyLogs.AnyAsync(other => other.Id == log.Id, cancellationToken))
        {
            context.StudyLogs.Update(log);
        }
        else
        {
            context.StudyLogs.Add(log);
        }

        await context.SaveChangesAsync(cancellationToken);
        return errors;
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context.StudyLogs.Where(log => log.Id == id).ExecuteDeleteAsync(cancellationToken);
    }
}
