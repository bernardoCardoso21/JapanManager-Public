using JapanManager.Web.Data;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.WorkHours;

public class JobService(IDbContextFactory<AppDbContext> contextFactory)
{
    public async Task<IReadOnlyList<Job>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var jobs = await context.Jobs.AsNoTracking().ToListAsync(cancellationToken);
        return jobs
            .OrderByDescending(job => job.Active)
            .ThenBy(job => job.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<ValidationError>> SaveAsync(
        Guid? id,
        JobInput input,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var jobs = await context.Jobs.ToListAsync(cancellationToken);

        var target = jobs.Find(job => job.Id == id);
        if (id is not null && target is null)
        {
            return [new(nameof(Job.Id), "This job no longer exists. It may have been deleted.")];
        }

        var errors = Validate(input, jobs.Where(job => job.Id != id));
        if (errors.Count > 0 || input.HourlyRate is not { } rate)
        {
            return errors;
        }

        if (target is null)
        {
            target = new Job();
            context.Jobs.Add(target);
        }

        target.Name = input.Name.Trim();
        target.HourlyRate = new Money(rate, Currency.JPY);
        target.Active = input.Active;
        await context.SaveChangesAsync(cancellationToken);
        return errors;
    }

    public async Task<IReadOnlyList<ValidationError>> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (await context.Shifts.AnyAsync(shift => shift.JobId == id, cancellationToken))
        {
            return [new(nameof(Job.Id), "This job has shifts. Mark it inactive instead.")];
        }

        await context.Jobs.Where(job => job.Id == id).ExecuteDeleteAsync(cancellationToken);
        return [];
    }

    private static List<ValidationError> Validate(JobInput input, IEnumerable<Job> others)
    {
        var errors = new List<ValidationError>();

        if (string.IsNullOrWhiteSpace(input.Name))
        {
            errors.Add(new(nameof(JobInput.Name), "Enter a name."));
        }
        else if (others.Any(job => string.Equals(job.Name, input.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            errors.Add(new(nameof(JobInput.Name), "A job with this name already exists."));
        }

        errors.AddRange(ExpenseService.ValidateAmount(input.HourlyRate, Currency.JPY, nameof(JobInput.HourlyRate)));
        return errors;
    }
}
