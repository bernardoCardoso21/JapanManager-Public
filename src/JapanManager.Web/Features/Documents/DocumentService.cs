using JapanManager.Web.Data;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.Documents;

public class DocumentService(IDbContextFactory<AppDbContext> contextFactory, UserClock userClock)
{
    public const int NoticeDays = 90;

    public const int UrgentDays = 7;

    // Only documents the user holds or has handed in can expire.
    public static ExpiryLevel GetExpiryLevel(Document document, DateOnly today)
    {
        if (document.Status is not (DocumentStatus.Have or DocumentStatus.Submitted)
            || document.ExpiryDate is not { } expiry)
        {
            return ExpiryLevel.None;
        }

        var days = expiry.DayNumber - today.DayNumber;
        return days switch
        {
            < 0 => ExpiryLevel.Expired,
            <= UrgentDays => ExpiryLevel.Urgent,
            <= NoticeDays => ExpiryLevel.Notice,
            _ => ExpiryLevel.None,
        };
    }

    // A document is still valid on its expiry date.
    public static bool IsExpired(Document document, DateOnly today) =>
        document.Status == DocumentStatus.Expired || document.ExpiryDate < today;

    public static List<ValidationError> Validate(Document document)
    {
        var errors = new List<ValidationError>();

        if (string.IsNullOrWhiteSpace(document.Name))
        {
            errors.Add(new(nameof(Document.Name), "Enter a name."));
        }

        if (document.ExpiryDate < document.IssueDate)
        {
            errors.Add(new(nameof(Document.ExpiryDate), "The expiry date can't be before the issue date."));
        }

        return errors;
    }

    public async Task<IReadOnlyList<DocumentGroup>> GetGroupsAsync(
        DocumentFilter filter,
        CancellationToken cancellationToken)
    {
        var today = await userClock.GetTodayAsync(cancellationToken);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var documents = await context.Documents.AsNoTracking().ToListAsync(cancellationToken);

        return documents
            .Select(document => new DocumentItem(
                document,
                GetExpiryLevel(document, today),
                IsExpired(document, today)))
            .Where(item => filter.Status is null || item.Document.Status == filter.Status)
            .Where(item => !filter.ExpiringOnly || item.Level != ExpiryLevel.None)
            .OrderBy(item => item.Document.Name, StringComparer.OrdinalIgnoreCase)
            .GroupBy(item => item.Document.Category)
            .OrderBy(group => group.Key)
            .Select(group => new DocumentGroup(group.Key, group.ToList()))
            .ToList();
    }

    public async Task<Document?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Documents.AsNoTracking()
            .SingleOrDefaultAsync(document => document.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<ValidationError>> SaveAsync(
        Document document,
        CancellationToken cancellationToken)
    {
        var errors = Validate(document);
        if (errors.Count > 0)
        {
            return errors;
        }

        document.Name = document.Name.Trim();
        document.Location = TrimToNull(document.Location);
        document.Notes = TrimToNull(document.Notes);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (await context.Documents.AnyAsync(other => other.Id == document.Id, cancellationToken))
        {
            context.Documents.Update(document);
        }
        else
        {
            context.Documents.Add(document);
        }

        await context.SaveChangesAsync(cancellationToken);
        return errors;
    }

    public async Task SetStatusAsync(Guid id, DocumentStatus status, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context.Documents
            .Where(document => document.Id == id)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(document => document.Status, status),
                cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context.Documents.Where(document => document.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    private static string? TrimToNull(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
