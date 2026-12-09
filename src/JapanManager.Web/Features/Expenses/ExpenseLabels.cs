namespace JapanManager.Web.Features.Expenses;

public static class ExpenseLabels
{
    public const string IcCardHint = "Log what you spend with the card. Don't log top-ups, because they only move money.";

    public static string Label(this PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "Cash",
        PaymentMethod.CardRevolut => "Card (Revolut)",
        PaymentMethod.CardOther => "Card (other)",
        PaymentMethod.WiseTransfer => "Wise transfer",
        PaymentMethod.BankTransfer => "Bank transfer",
        PaymentMethod.IcCard => "IC card (ICOCA/Suica)",
        _ => throw new ArgumentOutOfRangeException(nameof(method), method, null),
    };
}
