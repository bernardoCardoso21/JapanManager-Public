using JapanManager.Web.Features.Budget;
using JapanManager.Web.Features.Expenses;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class MonthlyBudgetChangeConfiguration : IEntityTypeConfiguration<MonthlyBudgetChange>
{
    public void Configure(EntityTypeBuilder<MonthlyBudgetChange> builder)
    {
        builder.Property(change => change.Id).ValueGeneratedNever();
        builder.ComplexProperty(change => change.OldAmount, MoneyMapping.Configure);
        builder.ComplexProperty(change => change.NewAmount, MoneyMapping.Configure);

        builder.HasOne<Category>()
            .WithMany()
            .HasForeignKey(change => change.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
