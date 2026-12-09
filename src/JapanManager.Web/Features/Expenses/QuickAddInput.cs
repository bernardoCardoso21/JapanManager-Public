using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Expenses;

public class QuickAddInput
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Currency Currency { get; set; } = Currency.JPY;

    public decimal? Amount { get; set; }

    public Guid CategoryId { get; set; }

    public PaymentMethod? PaymentMethod { get; set; }

    // Becomes the expense's description.
    public string? Note { get; set; }
}
