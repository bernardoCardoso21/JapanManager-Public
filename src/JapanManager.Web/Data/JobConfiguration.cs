using JapanManager.Web.Features.WorkHours;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class JobConfiguration : IEntityTypeConfiguration<Job>
{
    public void Configure(EntityTypeBuilder<Job> builder)
    {
        builder.Property(job => job.Id).ValueGeneratedNever();
        builder.Property(job => job.Name).UseCollation("NOCASE");
        builder.HasIndex(job => job.Name).IsUnique();
        builder.ComplexProperty(job => job.HourlyRate, MoneyMapping.Configure);
    }
}
