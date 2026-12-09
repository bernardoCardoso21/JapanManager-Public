using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Savings;

public class AccountInput
{
    public string Name { get; set; } = "";

    public Currency Currency { get; set; } = Currency.EUR;

    public AccountType Type { get; set; } = AccountType.Cash;
}

public class SavingsGoalInput
{
    public string Name { get; set; } = "";

    public Currency Currency { get; set; } = Currency.EUR;

    public decimal? Target { get; set; }

    public DateOnly? TargetDate { get; set; }
}

public class BalancesInput
{
    public DateOnly? Date { get; set; }

    public List<BalanceEntry> Entries { get; set; } = [];
}

// An entry without a balance is skipped.
public class BalanceEntry
{
    public Guid AccountId { get; set; }

    public decimal? Balance { get; set; }
}
