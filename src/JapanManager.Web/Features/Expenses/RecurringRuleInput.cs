using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Expenses;

public class RecurringRuleInput
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string Description { get; set; } = "";

    public Currency Currency { get; set; } = Currency.JPY;

    public decimal? Amount { get; set; }

    public Guid CategoryId { get; set; }

    public ExpenseBucket Bucket { get; set; } = ExpenseBucket.Living;

    public PaymentMethod? PaymentMethod { get; set; }

    public int DayOfMonth { get; set; } = 1;

    public DateOnly StartDate { get; set; }

    public DateOnly? EndDate { get; set; }
}
