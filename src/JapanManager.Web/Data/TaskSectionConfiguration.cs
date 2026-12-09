using JapanManager.Web.Features.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class TaskSectionConfiguration : IEntityTypeConfiguration<TaskSection>
{
    public void Configure(EntityTypeBuilder<TaskSection> builder)
    {
        builder.Property(section => section.Id).ValueGeneratedNever();
        builder.Property(section => section.Name).UseCollation("NOCASE");
        builder.HasIndex(section => section.Name).IsUnique();
    }
}
