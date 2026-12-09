using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Budget;

public class MonthlyBudgetChange
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid CategoryId { get; set; }

    // The first day of the month the new amount applies from.
    public DateOnly Month { get; set; }

    // What applied to the month before, including an amount carried forward. Null if there was no budget.
    public Money? OldAmount { get; set; }

    public required Money NewAmount { get; set; }

    public string? Reason { get; set; }

    public DateTimeOffset ChangedAt { get; set; }
}
