using System.Globalization;

namespace JapanManager.Web.Services;

public sealed record Money : IComparable<Money>
{
    public Money(decimal amount, Currency currency)
    {
        var minorUnitsPerUnit = MinorUnitsPerUnit(currency);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(
            decimal.Abs(amount),
            long.MaxValue / minorUnitsPerUnit,
            nameof(amount));

        if (!HasValidPrecision(amount, currency))
        {
            throw new ArgumentException(
                $"{currency} amounts can't have more than {DecimalPlaces(currency)} decimals.",
                nameof(amount));
        }

        MinorUnits = (long)(amount * minorUnitsPerUnit);
        Currency = currency;
    }

    // EF Core uses this constructor; its parameters match the mapped properties.
    private Money(long minorUnits, Currency currency)
    {
        MinorUnits = minorUnits;
        Currency = currency;
    }

    public decimal Amount => MinorUnits / MinorUnitsPerUnit(Currency);

    public Currency Currency { get; }

    private long MinorUnits { get; }

    public static bool HasValidPrecision(decimal amount, Currency currency) =>
        decimal.Round(amount, DecimalPlaces(currency)) == amount;

    public static Money Round(decimal amount, Currency currency) =>
        new(decimal.Round(amount, DecimalPlaces(currency), MidpointRounding.AwayFromZero), currency);

    public Money ConvertTo(Currency target, decimal eurJpy)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(eurJpy);

        if (target == Currency)
        {
            return this;
        }

        var converted = target == Currency.JPY ? Amount * eurJpy : Amount / eurJpy;
        return Round(converted, target);
    }

    // Converts before adding, so the total always equals the sum of the displayed items.
    public static Money Total(IEnumerable<(Money Money, decimal EurJpy)> items, Currency target) =>
        items.Aggregate(new Money(0m, target), (total, item) => total + item.Money.ConvertTo(target, item.EurJpy));

    public int CompareTo(Money? other)
    {
        if (other is null)
        {
            return 1;
        }

        EnsureSameCurrency(this, other);
        return MinorUnits.CompareTo(other.MinorUnits);
    }

    public override string ToString()
    {
        var sign = MinorUnits < 0 ? "-" : "";
        var symbol = Currency == Currency.EUR ? "€" : "¥";
        var number = Math.Abs(Amount).ToString($"N{DecimalPlaces(Currency)}", CultureInfo.InvariantCulture);
        return $"{sign}{symbol}{number}";
    }

    public static Money operator +(Money left, Money right)
    {
        EnsureSameCurrency(left, right);
        return new Money(checked(left.MinorUnits + right.MinorUnits), left.Currency);
    }

    public static Money operator -(Money left, Money right)
    {
        EnsureSameCurrency(left, right);
        return new Money(checked(left.MinorUnits - right.MinorUnits), left.Currency);
    }

    public static bool operator <(Money left, Money right) => left.CompareTo(right) < 0;

    public static bool operator >(Money left, Money right) => left.CompareTo(right) > 0;

    public static bool operator <=(Money left, Money right) => left.CompareTo(right) <= 0;

    public static bool operator >=(Money left, Money right) => left.CompareTo(right) >= 0;

    private static void EnsureSameCurrency(Money left, Money right)
    {
        if (left.Currency != right.Currency)
        {
            throw new InvalidOperationException(
                $"Can't combine {left.Currency} and {right.Currency}. Convert one of them first.");
        }
    }

    private static int DecimalPlaces(Currency currency) => currency switch
    {
        Currency.EUR => 2,
        Currency.JPY => 0,
        _ => throw new ArgumentOutOfRangeException(nameof(currency), currency, "Unknown currency."),
    };

    private static decimal MinorUnitsPerUnit(Currency currency) => DecimalPlaces(currency) == 2 ? 100m : 1m;
}
