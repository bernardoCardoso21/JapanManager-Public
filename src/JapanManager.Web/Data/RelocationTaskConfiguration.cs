using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Features.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class RelocationTaskConfiguration : IEntityTypeConfiguration<RelocationTask>
{
    public void Configure(EntityTypeBuilder<RelocationTask> builder)
    {
        builder.Property(task => task.Id).ValueGeneratedNever();
        builder.Property(task => task.Phase).HasConversion<string>();
        builder.Property(task => task.Status).HasConversion<string>();
        builder.Property(task => task.Priority).HasConversion<string>();
        builder.HasOne<TaskSection>()
            .WithMany()
            .HasForeignKey(task => task.SectionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Expense>()
            .WithMany()
            .HasForeignKey(task => task.PlannedExpenseId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
