using System.Globalization;
using JapanManager.Web.Data;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.WorkHours;

public class ShiftService(IDbContextFactory<AppDbContext> contextFactory, UserClock userClock)
{
    private static readonly DateOnly FirstDate = new(2000, 1, 1);
    private static readonly DateOnly LastDate = new(2099, 12, 31);

    // Warns instead of saving when the shift takes a total over a limit, unless the save is confirmed.
    public async Task<ShiftSaveResult> SaveAsync(
        Guid? id,
        ShiftInput input,
        bool confirmed,
        CancellationToken cancellationToken)
    {
        var errors = Validate(input);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var existing = id is null
            ? null
            : await context.Shifts.SingleOrDefaultAsync(shift => shift.Id == id, cancellationToken);
        if (id is not null && existing is null)
        {
            return new ShiftSaveResult([new(string.Empty, "This shift no longer exists. It may have been deleted.")], []);
        }

        var job = await context.Jobs.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == input.JobId, cancellationToken);
        if (job is null)
        {
            errors.Add(new(nameof(ShiftInput.JobId), "Choose a job."));
        }
        else if (!job.Active && existing?.JobId != job.Id)
        {
            errors.Add(new(nameof(ShiftInput.JobId), "This job is inactive. Choose an active job."));
        }

        if (errors.Count > 0 || job is null || input.StartTime is not { } start || input.EndTime is not { } end)
        {
            return new ShiftSaveResult(errors, []);
        }

        var shift = existing ?? new Shift();
        var rate = existing is not null && existing.JobId == job.Id ? existing.HourlyRate : job.HourlyRate;
        var candidate = new Shift
        {
            Id = shift.Id,
            JobId = job.Id,
            Date = input.Date,
            StartTime = new TimeOnly(start.Hour, start.Minute),
            EndTime = new TimeOnly(end.Hour, end.Minute),
            BreakMinutes = input.BreakMinutes ?? 0,
            HourlyRate = rate,
            Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim(),
        };

        var days = WorkHoursCalculator.SplitByDay(candidate);
        var weeks = days.Select(day => day.Date.WeekStart()).Distinct().ToList();

        // The break can leave the shift's start or end date with no minutes, but the shift still overlaps others there.
        var from = Min(weeks[0], candidate.Date).AddDays(-1);
        var to = Max(weeks[^1].AddDays(6), candidate.Date.AddDays(1));
        var others = await context.Shifts.AsNoTracking()
            .Include(other => other.Job)
            .Where(other => other.Id != candidate.Id && other.Date >= from && other.Date <= to)
            .ToListAsync(cancellationToken);

        if (others.FirstOrDefault(other => Overlaps(candidate, other)) is { } overlapping)
        {
            return new ShiftSaveResult([new(nameof(ShiftInput.StartTime), $"This overlaps {Describe(overlapping)}.")], []);
        }

        if (!confirmed)
        {
            var settings = await context.Settings.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? new AppSettings();
            var breaks = await GetBreaksAsync(context, weeks[0], to, cancellationToken);
            var before = existing is null ? others : others.Append(existing);
            var warnings = CheckLimits(before, others.Append(candidate), days, weeks, breaks, settings);
            if (warnings.Count > 0)
            {
                return new ShiftSaveResult([], warnings);
            }
        }

        shift.JobId = candidate.JobId;
        shift.Date = candidate.Date;
        shift.StartTime = candidate.StartTime;
        shift.EndTime = candidate.EndTime;
        shift.BreakMinutes = candidate.BreakMinutes;
        shift.HourlyRate = candidate.HourlyRate;
        shift.Notes = candidate.Notes;
        if (existing is null)
        {
            context.Shifts.Add(shift);
        }

        await context.SaveChangesAsync(cancellationToken);
        return new ShiftSaveResult([], []);
    }

    public async Task<Shift?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Shifts.AsNoTracking().SingleOrDefaultAsync(shift => shift.Id == id, cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context.Shifts.Where(shift => shift.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    // Includes planned future shifts, so that the warning comes before the work.
    public async Task<WorkWeek> GetWeekAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var today = await userClock.GetTodayAsync(cancellationToken);
        var weekStart = date.WeekStart();
        var weekEnd = weekStart.AddDays(6);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var settings = await context.Settings.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? new AppSettings();
        var breaks = await GetBreaksAsync(context, weekStart, weekEnd, cancellationToken);

        // A night shift that starts the Sunday before has minutes in this week.
        var shifts = await context.Shifts.AsNoTracking()
            .Include(shift => shift.Job)
            .Where(shift => shift.Date >= weekStart.AddDays(-1) && shift.Date <= weekEnd)
            .ToListAsync(cancellationToken);

        var perDay = MinutesPerDay(shifts);
        var weekDays = Enumerable.Range(0, 7).Select(offset => weekStart.AddDays(offset)).ToList();

        var rows = shifts
            .Where(shift => WorkHoursCalculator.SplitByDay(shift).Any(day => day.Date >= weekStart))
            .OrderBy(shift => shift.Date)
            .ThenBy(shift => shift.StartTime)
            .Select(shift => new ShiftRow(shift, WorkHoursCalculator.WorkedMinutes(shift), WorkHoursCalculator.Pay(shift)))
            .ToList();

        var breakDayLimits = weekDays
            .Where(day => perDay.GetValueOrDefault(day) > 0)
            .Select(day => (day, limit: WorkHoursCalculator.DailyLimitHours(day, breaks, settings)))
            .Where(item => item.limit is not null)
            .Select(item => new DayLimit(item.day, perDay[item.day], item.limit ?? 0))
            .ToList();

        var limit = WorkHoursCalculator.WeeklyLimitHours(weekStart, breaks, settings);
        return new WorkWeek(
            weekStart,
            today,
            weekDays.Sum(day => perDay.GetValueOrDefault(day)),
            limit,
            WorkHoursCalculator.IsBreakWeek(weekStart, breaks),
            weekDays.Count(day => WorkHoursCalculator.IsInBreak(day, breaks)),
            rows,
            breakDayLimits);
    }

    // Pay belongs to the month of the shift's start date.
    public async Task<IncomeSummary> GetIncomeAsync(int year, CancellationToken cancellationToken)
    {
        var first = new DateOnly(year, 1, 1);
        var last = new DateOnly(year, 12, 31);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var settings = await context.Settings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var shifts = await context.Shifts.AsNoTracking()
            .Where(shift => shift.Date >= first && shift.Date <= last)
            .ToListAsync(cancellationToken);

        var zero = new Money(0m, Currency.JPY);
        var months = Enumerable.Range(1, 12)
            .Select(month => new MonthIncome(
                month,
                shifts
                    .Where(shift => shift.Date.Month == month)
                    .Aggregate(zero, (total, shift) => total + WorkHoursCalculator.Pay(shift))))
            .ToList();

        return new IncomeSummary(
            year,
            months,
            months.Aggregate(zero, (total, month) => total + month.Gross),
            settings?.IncomeTaxThreshold);
    }

    public async Task<WorkCard> GetCardAsync(CancellationToken cancellationToken)
    {
        bool hasJobs;
        await using (var context = await contextFactory.CreateDbContextAsync(cancellationToken))
        {
            hasJobs = await context.Jobs.AnyAsync(cancellationToken);
        }

        var today = await userClock.GetTodayAsync(cancellationToken);
        return new WorkCard(hasJobs, await GetWeekAsync(today, cancellationToken));
    }

    private static List<ValidationError> Validate(ShiftInput input)
    {
        var errors = new List<ValidationError>();

        if (input.Date < FirstDate || input.Date > LastDate)
        {
            errors.Add(new(nameof(ShiftInput.Date), "Enter a date from 2000 to 2099."));
        }

        if (input.StartTime is null)
        {
            errors.Add(new(nameof(ShiftInput.StartTime), "Enter a start time."));
        }

        if (input.EndTime is null)
        {
            errors.Add(new(nameof(ShiftInput.EndTime), "Enter an end time."));
        }
        else if (input.StartTime is { } start
            && start.Hour == input.EndTime.Value.Hour
            && start.Minute == input.EndTime.Value.Minute)
        {
            errors.Add(new(nameof(ShiftInput.EndTime), "The end time can't be the same as the start time."));
        }

        if (input.BreakMinutes is null or < 0)
        {
            errors.Add(new(nameof(ShiftInput.BreakMinutes), "The break must be 0 minutes or more."));
        }
        else if (errors.Count == 0
            && input.StartTime is { } from
            && input.EndTime is { } to
            && input.BreakMinutes >= WorkHoursCalculator.DurationMinutes(from, to))
        {
            errors.Add(new(nameof(ShiftInput.BreakMinutes), "The break must be shorter than the shift."));
        }

        return errors;
    }

    // Warns only where the save adds minutes, so shortening a shift in a week already over the limit is not blocked.
    private static List<LimitWarning> CheckLimits(
        IEnumerable<Shift> before,
        IEnumerable<Shift> shifts,
        IReadOnlyList<DayMinutes> shiftDays,
        IReadOnlyList<DateOnly> weeks,
        IReadOnlyList<BreakPeriod> breaks,
        AppSettings settings)
    {
        var perDayBefore = MinutesPerDay(before);
        var perDay = MinutesPerDay(shifts);
        var warnings = new List<LimitWarning>();

        foreach (var weekStart in weeks)
        {
            var total = WeekMinutes(perDay, weekStart);
            var limit = WorkHoursCalculator.WeeklyLimitHours(weekStart, breaks, settings);
            if (WorkHoursCalculator.Status(total, limit) == LimitStatus.Over && total > WeekMinutes(perDayBefore, weekStart))
            {
                warnings.Add(new LimitWarning(
                    LimitKind.Weekly,
                    weekStart,
                    limit,
                    total,
                    WorkHoursCalculator.IsBreakWeek(weekStart, breaks)));
            }
        }

        foreach (var day in shiftDays)
        {
            if (WorkHoursCalculator.DailyLimitHours(day.Date, breaks, settings) is { } limit
                && WorkHoursCalculator.Status(perDay[day.Date], limit) == LimitStatus.Over
                && perDay[day.Date] > perDayBefore.GetValueOrDefault(day.Date))
            {
                warnings.Add(new LimitWarning(LimitKind.Daily, day.Date, limit, perDay[day.Date], IsBreak: true));
            }
        }

        return warnings;
    }

    private static int WeekMinutes(Dictionary<DateOnly, int> perDay, DateOnly weekStart) =>
        Enumerable.Range(0, 7).Sum(offset => perDay.GetValueOrDefault(weekStart.AddDays(offset)));

    private static DateOnly Min(DateOnly first, DateOnly second) => first < second ? first : second;

    private static DateOnly Max(DateOnly first, DateOnly second) => first > second ? first : second;

    private static Dictionary<DateOnly, int> MinutesPerDay(IEnumerable<Shift> shifts) =>
        shifts
            .SelectMany(WorkHoursCalculator.SplitByDay)
            .GroupBy(day => day.Date)
            .ToDictionary(group => group.Key, group => group.Sum(day => day.Minutes));

    private static bool Overlaps(Shift shift, Shift other)
    {
        var (start, end) = Interval(shift);
        var (otherStart, otherEnd) = Interval(other);
        return start < otherEnd && otherStart < end;
    }

    private static (DateTime Start, DateTime End) Interval(Shift shift)
    {
        var start = shift.Date.ToDateTime(shift.StartTime);
        return (start, start.AddMinutes(WorkHoursCalculator.DurationMinutes(shift.StartTime, shift.EndTime)));
    }

    private static string Describe(Shift shift) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{shift.Job?.Name} on {shift.Date:ddd d MMM}, {shift.StartTime:HH\\:mm}–{shift.EndTime:HH\\:mm}");

    private static Task<List<BreakPeriod>> GetBreaksAsync(
        AppDbContext context,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken) =>
        context.BreakPeriods.AsNoTracking()
            .Where(period => period.StartDate <= to && from <= period.EndDate)
            .ToListAsync(cancellationToken);
}
