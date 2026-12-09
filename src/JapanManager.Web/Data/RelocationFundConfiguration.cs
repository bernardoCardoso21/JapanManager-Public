using JapanManager.Web.Features.Budget;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class RelocationFundConfiguration : IEntityTypeConfiguration<RelocationFund>
{
    public void Configure(EntityTypeBuilder<RelocationFund> builder)
    {
        builder.Property(fund => fund.Id).ValueGeneratedNever();
        builder.ComplexProperty(fund => fund.StartingAmount, MoneyMapping.Configure);
    }
}
