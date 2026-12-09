using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Budget;

// Applies from its month until the category's next entry.
public class MonthlyBudget
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid CategoryId { get; set; }

    // The first day of the month.
    public DateOnly Month { get; set; }

    public required Money Amount { get; set; }

    public string? Reason { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
