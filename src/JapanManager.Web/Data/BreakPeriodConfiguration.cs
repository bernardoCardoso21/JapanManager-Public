using JapanManager.Web.Features.WorkHours;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class BreakPeriodConfiguration : IEntityTypeConfiguration<BreakPeriod>
{
    public void Configure(EntityTypeBuilder<BreakPeriod> builder)
    {
        builder.Property(period => period.Id).ValueGeneratedNever();
        builder.HasIndex(period => period.StartDate);
    }
}
