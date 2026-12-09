using JapanManager.Web.Features.Budget;
using JapanManager.Web.Features.Expenses;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class MonthlyBudgetConfiguration : IEntityTypeConfiguration<MonthlyBudget>
{
    public void Configure(EntityTypeBuilder<MonthlyBudget> builder)
    {
        builder.Property(budget => budget.Id).ValueGeneratedNever();
        builder.ComplexProperty(budget => budget.Amount, MoneyMapping.Configure);
        builder.HasIndex(budget => new { budget.CategoryId, budget.Month }).IsUnique();

        builder.HasOne<Category>()
            .WithMany()
            .HasForeignKey(budget => budget.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
