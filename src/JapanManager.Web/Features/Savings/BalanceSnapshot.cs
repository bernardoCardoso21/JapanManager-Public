using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Savings;

public class BalanceSnapshot
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid AccountId { get; set; }

    public DateOnly Date { get; set; }

    // Can be zero or negative. Its currency is the account's.
    public required Money Balance { get; set; }
}
