using JapanManager.Web.Data;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.Study;

public class StudyActivityService(IDbContextFactory<AppDbContext> contextFactory)
{
    public async Task<IReadOnlyList<StudyActivity>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.StudyActivities.AsNoTracking()
            .OrderBy(activity => activity.SortOrder)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ValidationError>> AddAsync(string name, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var activities = await context.StudyActivities.ToListAsync(cancellationToken);

        var errors = ValidateName(name, activities);
        if (errors.Count > 0)
        {
            return errors;
        }

        var sortOrder = activities.Count == 0 ? 1 : activities.Max(activity => activity.SortOrder) + 1;
        context.StudyActivities.Add(new StudyActivity { Name = name.Trim(), SortOrder = sortOrder });
        await context.SaveChangesAsync(cancellationToken);
        return errors;
    }

    public async Task<IReadOnlyList<ValidationError>> RenameAsync(
        Guid id,
        string name,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var activities = await context.StudyActivities.ToListAsync(cancellationToken);

        var errors = ValidateName(name, activities.Where(activity => activity.Id != id));
        if (errors.Count > 0)
        {
            return errors;
        }

        if (activities.Find(activity => activity.Id == id) is { } target)
        {
            target.Name = name.Trim();
            await context.SaveChangesAsync(cancellationToken);
        }

        return errors;
    }

    public async Task MoveAsync(Guid id, int offset, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var activities = await context.StudyActivities
            .OrderBy(activity => activity.SortOrder)
            .ToListAsync(cancellationToken);

        var from = activities.FindIndex(activity => activity.Id == id);
        var to = from + offset;
        if (from < 0 || to < 0 || to >= activities.Count)
        {
            return;
        }

        (activities[from].SortOrder, activities[to].SortOrder) = (activities[to].SortOrder, activities[from].SortOrder);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ValidationError>> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (await context.StudyLogs.AnyAsync(log => log.ActivityId == id, cancellationToken))
        {
            return [new(nameof(StudyActivity.Id), "This activity is in use. Change or delete its logs first.")];
        }

        await context.StudyActivities.Where(activity => activity.Id == id).ExecuteDeleteAsync(cancellationToken);
        return [];
    }

    private static List<ValidationError> ValidateName(string name, IEnumerable<StudyActivity> others)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return [new(nameof(StudyActivity.Name), "Enter a name.")];
        }

        return others.Any(activity => string.Equals(activity.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
            ? [new(nameof(StudyActivity.Name), "An activity with this name already exists.")]
            : [];
    }
}
