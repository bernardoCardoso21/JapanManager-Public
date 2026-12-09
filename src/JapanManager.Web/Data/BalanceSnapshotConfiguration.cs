using JapanManager.Web.Features.Savings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class BalanceSnapshotConfiguration : IEntityTypeConfiguration<BalanceSnapshot>
{
    public void Configure(EntityTypeBuilder<BalanceSnapshot> builder)
    {
        builder.Property(snapshot => snapshot.Id).ValueGeneratedNever();
        builder.ComplexProperty(snapshot => snapshot.Balance, MoneyMapping.Configure);
        builder.HasIndex(snapshot => new { snapshot.AccountId, snapshot.Date }).IsUnique();

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(snapshot => snapshot.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
