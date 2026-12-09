using System.Globalization;
using JapanManager.Web.Services;

namespace JapanManager.Tests;

public class MoneyTests
{
    private static Money Eur(decimal amount) => new(amount, Currency.EUR);

    private static Money Jpy(decimal amount) => new(amount, Currency.JPY);

    [Theory]
    [InlineData("10.5", Currency.JPY)]
    [InlineData("1.234", Currency.EUR)]
    [InlineData("-0.001", Currency.EUR)]
    public void Constructor_TooManyDecimals_Throws(string amount, Currency currency)
    {
        Assert.Throws<ArgumentException>(
            () => new Money(decimal.Parse(amount, CultureInfo.InvariantCulture), currency));
    }

    [Theory]
    [InlineData("92233720368547758.08", Currency.EUR)]
    [InlineData("-92233720368547758.08", Currency.EUR)]
    [InlineData("9223372036854775808", Currency.JPY)]
    [InlineData("79228162514264337593543950335", Currency.EUR)]
    public void Constructor_AmountTooLarge_Throws(string amount, Currency currency)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new Money(decimal.Parse(amount, CultureInfo.InvariantCulture), currency));
    }

    [Fact]
    public void Constructor_LargestAmount_IsAccepted()
    {
        Assert.Equal(92233720368547758.07m, Eur(92233720368547758.07m).Amount);
        Assert.Equal(9223372036854775807m, Jpy(9223372036854775807m).Amount);
    }

    [Fact]
    public void Constructor_UnknownCurrency_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Money(1m, (Currency)99));
    }

    [Fact]
    public void Constructor_TrailingZeros_AreAccepted()
    {
        Assert.Equal(Eur(1.23m), Eur(1.2300m));
        Assert.Equal(10m, Jpy(10.00m).Amount);
    }

    [Fact]
    public void Round_Midpoint_RoundsAwayFromZeroToCurrencyPrecision()
    {
        Assert.Equal(Jpy(3m), Money.Round(2.5m, Currency.JPY));
        Assert.Equal(Jpy(-3m), Money.Round(-2.5m, Currency.JPY));
        Assert.Equal(Eur(0.13m), Money.Round(0.125m, Currency.EUR));
    }

    [Fact]
    public void ConvertTo_EurToJpy_MultipliesByRate()
    {
        Assert.Equal(Jpy(185m), Eur(1m).ConvertTo(Currency.JPY, 185m));
    }

    [Fact]
    public void ConvertTo_JpyToEur_DividesByRate()
    {
        Assert.Equal(Eur(3121.62m), Jpy(577_500m).ConvertTo(Currency.EUR, 185m));
    }

    [Fact]
    public void ConvertTo_SameCurrency_KeepsAmount()
    {
        Assert.Equal(Eur(12.34m), Eur(12.34m).ConvertTo(Currency.EUR, 185m));
    }

    [Theory]
    [InlineData("0.01", "150", "2")]
    [InlineData("-0.01", "150", "-2")]
    [InlineData("0.01", "250", "3")]
    [InlineData("-0.01", "250", "-3")]
    public void ConvertTo_JpyMidpoint_RoundsAwayFromZero(string eur, string rate, string expectedJpy)
    {
        var converted = Eur(decimal.Parse(eur, CultureInfo.InvariantCulture))
            .ConvertTo(Currency.JPY, decimal.Parse(rate, CultureInfo.InvariantCulture));

        Assert.Equal(Jpy(decimal.Parse(expectedJpy, CultureInfo.InvariantCulture)), converted);
    }

    [Theory]
    [InlineData(1, "0.01")]
    [InlineData(-1, "-0.01")]
    [InlineData(5, "0.03")]
    [InlineData(-5, "-0.03")]
    public void ConvertTo_EurMidpoint_RoundsAwayFromZero(int jpy, string expectedEur)
    {
        Assert.Equal(
            Eur(decimal.Parse(expectedEur, CultureInfo.InvariantCulture)),
            Jpy(jpy).ConvertTo(Currency.EUR, 200m));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-185)]
    public void ConvertTo_RateNotPositive_Throws(int rate)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Eur(1m).ConvertTo(Currency.JPY, rate));
    }

    [Fact]
    public void AddAndSubtract_SameCurrency_ReturnsExactAmount()
    {
        Assert.Equal(Eur(0.30m), Eur(0.10m) + Eur(0.20m));
        Assert.Equal(Jpy(-50m), Jpy(100m) - Jpy(150m));
    }

    [Fact]
    public void AddAndSubtract_DifferentCurrencies_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => Eur(1m) + Jpy(1m));
        Assert.Throws<InvalidOperationException>(() => Eur(1m) - Jpy(1m));
    }

    [Fact]
    public void Compare_SameCurrency_OrdersByAmount()
    {
        Assert.True(Eur(1m) < Eur(2m));
        Assert.True(Eur(2m) > Eur(1m));
        Assert.True(Eur(2m) <= Eur(2m));
        Assert.True(Eur(2m) >= Eur(2m));
    }

    [Fact]
    public void Compare_DifferentCurrencies_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => Eur(1m) < Jpy(1m));
        Assert.Throws<InvalidOperationException>(() => Eur(1m).CompareTo(Jpy(1m)));
    }

    [Fact]
    public void Total_ItemsWithOwnRates_EqualsSumOfConvertedItems()
    {
        // Each ¥1 is €0.005 and rounds up to €0.01, so rounding only the sum would give €0.02.
        var total = Money.Total([(Jpy(1m), 200m), (Jpy(1m), 200m), (Jpy(1m), 200m), (Eur(1m), 150m)], Currency.EUR);

        Assert.Equal(Eur(1.03m), total);
        Assert.Equal(
            Jpy(335m),
            Money.Total([(Eur(1m), 150m), (Eur(1m), 185m)], Currency.JPY));
    }

    [Fact]
    public void Total_NoItems_IsZeroInTargetCurrency()
    {
        Assert.Equal(Jpy(0m), Money.Total([], Currency.JPY));
    }

    [Theory]
    [InlineData("1234.5", Currency.EUR, "€1,234.50")]
    [InlineData("577500", Currency.JPY, "¥577,500")]
    [InlineData("-5", Currency.EUR, "-€5.00")]
    [InlineData("0", Currency.JPY, "¥0")]
    public void ToString_AnyCulture_UsesFixedFormat(string amount, Currency currency, string expected)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-PT");

            Assert.Equal(expected, new Money(decimal.Parse(amount, CultureInfo.InvariantCulture), currency).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
