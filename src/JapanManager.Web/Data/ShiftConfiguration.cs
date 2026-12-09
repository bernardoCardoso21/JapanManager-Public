using JapanManager.Web.Features.WorkHours;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class ShiftConfiguration : IEntityTypeConfiguration<Shift>
{
    public void Configure(EntityTypeBuilder<Shift> builder)
    {
        builder.Property(shift => shift.Id).ValueGeneratedNever();
        builder.HasIndex(shift => shift.Date);
        builder.ComplexProperty(shift => shift.HourlyRate, MoneyMapping.Configure);
        builder.HasOne(shift => shift.Job)
            .WithMany()
            .HasForeignKey(shift => shift.JobId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
