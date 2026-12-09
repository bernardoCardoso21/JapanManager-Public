using JapanManager.Web.Features.Savings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.Property(account => account.Id).ValueGeneratedNever();
        builder.Property(account => account.Name).UseCollation("NOCASE");
        builder.Property(account => account.Currency).HasConversion<string>();
        builder.Property(account => account.Type).HasConversion<string>();
        builder.HasIndex(account => account.Name).IsUnique();
    }
}
