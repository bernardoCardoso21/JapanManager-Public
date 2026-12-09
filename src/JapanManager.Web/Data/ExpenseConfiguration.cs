using JapanManager.Web.Features.Expenses;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> builder)
    {
        builder.Property(expense => expense.Id).ValueGeneratedNever();
        builder.Property(expense => expense.Bucket).HasConversion<string>();
        builder.Property(expense => expense.Status).HasConversion<string>();
        builder.Property(expense => expense.PaymentMethod).HasConversion<string>();
        builder.ComplexProperty(expense => expense.Planned, MoneyMapping.Configure);
        builder.ComplexProperty(expense => expense.Actual, MoneyMapping.Configure);
        builder.Ignore(expense => expense.Amount);
        builder.Ignore(expense => expense.Variance);

        // TEXT keeps the rate exact; SQLite's REAL would be floating point.
        builder.Property(expense => expense.RateEurJpy).HasColumnType("TEXT");

        builder.HasOne<Category>()
            .WithMany()
            .HasForeignKey(expense => expense.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<RecurringRule>()
            .WithMany()
            .HasForeignKey(expense => expense.RecurringRuleId)
            .OnDelete(DeleteBehavior.SetNull);

        // Prevents duplicates when two tabs generate at once. SQLite allows any number of rows without a rule.
        builder.HasIndex(expense => new { expense.RecurringRuleId, expense.RecurringMonth }).IsUnique();
    }
}
