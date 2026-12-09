using JapanManager.Web.Features.Savings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class SavingsGoalConfiguration : IEntityTypeConfiguration<SavingsGoal>
{
    public void Configure(EntityTypeBuilder<SavingsGoal> builder)
    {
        builder.Property(goal => goal.Id).ValueGeneratedNever();
        builder.ComplexProperty(goal => goal.Target, MoneyMapping.Configure);
    }
}
