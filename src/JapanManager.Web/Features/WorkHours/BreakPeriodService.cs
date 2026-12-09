using JapanManager.Web.Data;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.WorkHours;

public class BreakPeriodService(IDbContextFactory<AppDbContext> contextFactory)
{
    public async Task<IReadOnlyList<BreakPeriod>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.BreakPeriods.AsNoTracking()
            .OrderBy(period => period.StartDate)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ValidationError>> AddAsync(
        BreakPeriodInput input,
        CancellationToken cancellationToken)
    {
        var errors = new List<ValidationError>();

        if (string.IsNullOrWhiteSpace(input.Name))
        {
            errors.Add(new(nameof(BreakPeriodInput.Name), "Enter a name."));
        }

        if (input.StartDate is null)
        {
            errors.Add(new(nameof(BreakPeriodInput.StartDate), "Enter a start date."));
        }

        if (input.EndDate is null)
        {
            errors.Add(new(nameof(BreakPeriodInput.EndDate), "Enter an end date."));
        }
        else if (input.EndDate < input.StartDate)
        {
            errors.Add(new(nameof(BreakPeriodInput.EndDate), "The end date can't be before the start date."));
        }

        if (errors.Count > 0 || input.StartDate is not { } start || input.EndDate is not { } end)
        {
            return errors;
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var overlapping = await context.BreakPeriods.AsNoTracking()
            .FirstOrDefaultAsync(period => period.StartDate <= end && start <= period.EndDate, cancellationToken);
        if (overlapping is not null)
        {
            return [new(nameof(BreakPeriodInput.StartDate), $"This period overlaps {overlapping.Name}.")];
        }

        context.BreakPeriods.Add(new BreakPeriod { Name = input.Name.Trim(), StartDate = start, EndDate = end });
        await context.SaveChangesAsync(cancellationToken);
        return errors;
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context.BreakPeriods.Where(period => period.Id == id).ExecuteDeleteAsync(cancellationToken);
    }
}
