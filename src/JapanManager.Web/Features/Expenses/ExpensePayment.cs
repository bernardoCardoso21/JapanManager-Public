using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Expenses;

public class ExpensePayment
{
    public required Guid ExpenseId { get; init; }

    public required string Description { get; init; }

    public required Money Planned { get; init; }

    public decimal? Amount { get; set; }

    public DateOnly Date { get; set; }

    public PaymentMethod? Method { get; set; }
}
