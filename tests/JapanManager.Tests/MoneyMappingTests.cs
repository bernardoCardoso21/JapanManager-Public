using JapanManager.Web.Data;
using JapanManager.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Tests;

public sealed class MoneyMappingTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public MoneyMappingTests()
    {
        _connection.Open();
        using var context = CreateContext();
        context.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    [Theory]
    [InlineData(123456, Currency.EUR)]
    [InlineData(-1, Currency.EUR)]
    [InlineData(577500, Currency.JPY)]
    [InlineData(0, Currency.JPY)]
    public async Task SaveChanges_Money_RoundTripsAsMinorUnits(long minorUnits, Currency currency)
    {
        var money = new Money(currency == Currency.EUR ? minorUnits / 100m : minorUnits, currency);

        await SaveAsync(new Sample { Required = money, Optional = money });

        var loaded = await LoadAsync();
        Assert.Equal(money, loaded.Required);
        Assert.Equal(money, loaded.Optional);
        Assert.Equal(money.Amount, loaded.Required.Amount);
        Assert.Equal(
            $"integer {minorUnits} {currency}",
            await ScalarAsync(
                "SELECT typeof(Required_MinorUnits) || ' ' || Required_MinorUnits || ' ' || Required_Currency FROM Samples"));
    }

    [Fact]
    public async Task SaveChanges_OptionalMoneyMissing_RoundTripsAsNull()
    {
        await SaveAsync(new Sample { Required = new Money(1m, Currency.EUR) });

        Assert.Null((await LoadAsync()).Optional);
        Assert.Equal(
            1L,
            await ScalarAsync(
                "SELECT COUNT(*) FROM Samples WHERE Optional_MinorUnits IS NULL AND Optional_Currency IS NULL"));
    }

    [Fact]
    public async Task SaveChanges_OptionalMoneySetChangedAndCleared_PersistsEachStep()
    {
        await SaveAsync(new Sample { Required = new Money(1m, Currency.EUR) });

        foreach (var value in new[] { new Money(5m, Currency.JPY), new Money(7.25m, Currency.EUR), null })
        {
            await using (var context = CreateContext())
            {
                var sample = await context.Samples.SingleAsync();
                sample.Optional = value;
                await context.SaveChangesAsync();
            }

            Assert.Equal(value, (await LoadAsync()).Optional);
        }
    }

    private async Task SaveAsync(Sample sample)
    {
        await using var context = CreateContext();
        context.Samples.Add(sample);
        await context.SaveChangesAsync();
    }

    private async Task<Sample> LoadAsync()
    {
        await using var context = CreateContext();
        return await context.Samples.AsNoTracking().SingleAsync();
    }

    private async Task<object?> ScalarAsync(string sql)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync();
    }

    private SampleContext CreateContext() =>
        new(new DbContextOptionsBuilder<SampleContext>().UseSqlite(_connection).Options);

    private sealed class Sample
    {
        public Guid Id { get; set; } = Guid.CreateVersion7();

        public required Money Required { get; set; }

        public Money? Optional { get; set; }
    }

    private sealed class SampleContext(DbContextOptions<SampleContext> options) : DbContext(options)
    {
        public DbSet<Sample> Samples => Set<Sample>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<Sample>(builder =>
            {
                builder.Property(sample => sample.Id).ValueGeneratedNever();
                builder.ComplexProperty(sample => sample.Required, MoneyMapping.Configure);
                builder.ComplexProperty(sample => sample.Optional, MoneyMapping.Configure);
            });
    }
}
