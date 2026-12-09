using JapanManager.Web.Features.Study;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class StudyActivityConfiguration : IEntityTypeConfiguration<StudyActivity>
{
    public void Configure(EntityTypeBuilder<StudyActivity> builder)
    {
        builder.Property(activity => activity.Id).ValueGeneratedNever();
        builder.Property(activity => activity.Name).UseCollation("NOCASE");
        builder.HasIndex(activity => activity.Name).IsUnique();
    }
}
