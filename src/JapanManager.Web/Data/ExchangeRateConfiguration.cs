using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class ExchangeRateConfiguration : IEntityTypeConfiguration<ExchangeRate>
{
    public void Configure(EntityTypeBuilder<ExchangeRate> builder)
    {
        builder.HasKey(rate => rate.Date);

        // TEXT keeps the rate exact; SQLite's REAL would be floating point.
        builder.Property(rate => rate.EurJpy).HasColumnType("TEXT");
    }
}
