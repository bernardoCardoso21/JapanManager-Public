using JapanManager.Web.Features.Expenses;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class RecurringRuleConfiguration : IEntityTypeConfiguration<RecurringRule>
{
    public void Configure(EntityTypeBuilder<RecurringRule> builder)
    {
        builder.Property(rule => rule.Id).ValueGeneratedNever();
        builder.Property(rule => rule.Bucket).HasConversion<string>();
        builder.Property(rule => rule.PaymentMethod).HasConversion<string>();
        builder.ComplexProperty(rule => rule.Amount, MoneyMapping.Configure);

        builder.HasOne<Category>()
            .WithMany()
            .HasForeignKey(rule => rule.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
