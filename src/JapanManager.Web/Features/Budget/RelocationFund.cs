using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Budget;

public class RelocationFund
{
    // A fixed key makes a second fund row impossible.
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000001");

    public Guid Id { get; set; } = SingletonId;

    // The fund before any recorded relocation expense.
    public required Money StartingAmount { get; set; }
}
