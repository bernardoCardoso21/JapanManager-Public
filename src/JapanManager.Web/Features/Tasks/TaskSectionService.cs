using JapanManager.Web.Data;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.Tasks;

public class TaskSectionService(IDbContextFactory<AppDbContext> contextFactory)
{
    public async Task<IReadOnlyList<TaskSection>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.TaskSections.AsNoTracking()
            .OrderBy(section => section.SortOrder)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ValidationError>> AddAsync(string name, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var sections = await context.TaskSections.ToListAsync(cancellationToken);

        var errors = ValidateName(name, sections);
        if (errors.Count > 0)
        {
            return errors;
        }

        var sortOrder = sections.Count == 0 ? 1 : sections.Max(section => section.SortOrder) + 1;
        context.TaskSections.Add(new TaskSection { Name = name.Trim(), SortOrder = sortOrder });
        await context.SaveChangesAsync(cancellationToken);
        return errors;
    }

    public async Task<IReadOnlyList<ValidationError>> RenameAsync(
        Guid id,
        string name,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var sections = await context.TaskSections.ToListAsync(cancellationToken);

        var errors = ValidateName(name, sections.Where(section => section.Id != id));
        if (errors.Count > 0)
        {
            return errors;
        }

        if (sections.Find(section => section.Id == id) is { } target)
        {
            target.Name = name.Trim();
            await context.SaveChangesAsync(cancellationToken);
        }

        return errors;
    }

    public async Task MoveAsync(Guid id, int offset, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var sections = await context.TaskSections
            .OrderBy(section => section.SortOrder)
            .ToListAsync(cancellationToken);

        var from = sections.FindIndex(section => section.Id == id);
        var to = from + offset;
        if (from < 0 || to < 0 || to >= sections.Count)
        {
            return;
        }

        (sections[from].SortOrder, sections[to].SortOrder) = (sections[to].SortOrder, sections[from].SortOrder);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ValidationError>> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (await context.Tasks.AnyAsync(task => task.SectionId == id, cancellationToken))
        {
            return [new(nameof(TaskSection.Id), "Move or delete this section's tasks first.")];
        }

        await context.TaskSections.Where(section => section.Id == id).ExecuteDeleteAsync(cancellationToken);
        return [];
    }

    private static List<ValidationError> ValidateName(string name, IEnumerable<TaskSection> others)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return [new(nameof(TaskSection.Name), "Enter a name.")];
        }

        return others.Any(section => string.Equals(section.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
            ? [new(nameof(TaskSection.Name), "A section with this name already exists.")]
            : [];
    }
}
