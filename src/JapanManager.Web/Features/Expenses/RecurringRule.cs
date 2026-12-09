using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Expenses;

public class RecurringRule
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string Description { get; set; } = "";

    public required Money Amount { get; set; }

    public Guid CategoryId { get; set; }

    public ExpenseBucket Bucket { get; set; }

    public PaymentMethod? PaymentMethod { get; set; }

    public int DayOfMonth { get; set; }

    public DateOnly StartDate { get; set; }

    public DateOnly? EndDate { get; set; }

    public bool Active { get; set; } = true;
}
