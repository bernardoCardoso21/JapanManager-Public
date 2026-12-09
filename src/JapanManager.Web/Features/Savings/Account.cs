using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Savings;

public enum AccountType
{
    Cash,
    Investment,
}

public class Account
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string Name { get; set; } = "";

    public Currency Currency { get; set; }

    public AccountType Type { get; set; }

    public bool Active { get; set; } = true;
}
