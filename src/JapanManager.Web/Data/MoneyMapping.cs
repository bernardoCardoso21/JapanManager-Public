using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public static class MoneyMapping
{
    // Use with ComplexProperty for both Money and Money? properties.
    public static void Configure(ComplexPropertyBuilder<Money> builder)
    {
        // Private in Money, so that only the database mapping deals with minor units.
        builder.Property<long>("MinorUnits");
        builder.Property(money => money.Currency).HasConversion<string>();
        builder.Ignore(money => money.Amount);
    }
}
