using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Expenses;

// What the form and the seed file provide. One currency applies to both amounts.
public class ExpenseInput
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public DateOnly Date { get; set; }

    public string Description { get; set; } = "";

    public Guid CategoryId { get; set; }

    public ExpenseBucket Bucket { get; set; } = ExpenseBucket.Relocation;

    public ExpenseStatus Status { get; set; } = ExpenseStatus.Planned;

    public Currency Currency { get; set; } = Currency.EUR;

    public decimal? PlannedAmount { get; set; }

    public decimal? ActualAmount { get; set; }

    public PaymentMethod? PaymentMethod { get; set; }

    public string? Notes { get; set; }
}
