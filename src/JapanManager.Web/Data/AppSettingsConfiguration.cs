using JapanManager.Web.Features.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class AppSettingsConfiguration : IEntityTypeConfiguration<AppSettings>
{
    public void Configure(EntityTypeBuilder<AppSettings> builder)
    {
        builder.Property(settings => settings.Id).ValueGeneratedNever();
        builder.Property(settings => settings.DisplayCurrency).HasConversion<string>();

        // TEXT keeps the rate exact; SQLite's REAL would be floating point.
        builder.Property(settings => settings.PlanningRateEurJpy).HasColumnType("TEXT");

        builder.ComplexProperty(settings => settings.IncomeTaxThreshold, MoneyMapping.Configure);
    }
}
