using JapanManager.Web.Features.Study;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class StudyLogConfiguration : IEntityTypeConfiguration<StudyLog>
{
    public void Configure(EntityTypeBuilder<StudyLog> builder)
    {
        builder.Property(log => log.Id).ValueGeneratedNever();
        builder.HasIndex(log => log.Date);
        builder.HasOne(log => log.Activity)
            .WithMany()
            .HasForeignKey(log => log.ActivityId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
