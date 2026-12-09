using JapanManager.Web.Features.Expenses;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JapanManager.Web.Data;

public class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.Property(category => category.Id).ValueGeneratedNever();
        builder.Property(category => category.Name).UseCollation("NOCASE");
        builder.HasIndex(category => category.Name).IsUnique();
    }
}
