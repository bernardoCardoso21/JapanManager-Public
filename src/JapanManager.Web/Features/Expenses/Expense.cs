using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Expenses;

public class Expense
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    // The expected date while planned, and the payment date once paid.
    public DateOnly Date { get; set; }

    public string Description { get; set; } = "";

    public Guid CategoryId { get; set; }

    public ExpenseBucket Bucket { get; set; }

    public ExpenseStatus Status { get; set; }

    public Money? Planned { get; set; }

    public Money? Actual { get; set; }

    public PaymentMethod? PaymentMethod { get; set; }

    // The rate on the payment date. Planned expenses have none and convert at the planning rate.
    public decimal? RateEurJpy { get; set; }

    public string? Notes { get; set; }

    public Guid? RecurringRuleId { get; set; }

    // The first day of the month this entry was generated for. It stays the same when the date changes.
    public DateOnly? RecurringMonth { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Money Amount => (Status == ExpenseStatus.Paid ? Actual : Planned)
        ?? throw new InvalidOperationException($"Expense {Id} is {Status} but has no amount for that status.");

    // Positive means overspent.
    public Money? Variance => Planned is not null && Actual is not null ? Actual - Planned : null;
}
