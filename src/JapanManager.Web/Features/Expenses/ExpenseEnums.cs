namespace JapanManager.Web.Features.Expenses;

public enum ExpenseBucket
{
    Relocation,
    Living,
}

public enum ExpenseStatus
{
    Planned,
    Paid,

    // A generated entry that was deleted. The row stays so that it isn't generated again.
    Skipped,
}

public enum PaymentMethod
{
    Cash,
    CardRevolut,
    CardOther,
    WiseTransfer,
    BankTransfer,
    IcCard,
}
