using System.Globalization;
using JapanManager.Web.Features.Savings;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Tests;

public sealed class SavingsServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2027, 1, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2027, 1, 15);

    private readonly TestDatabase _database = new();
    private readonly SavingsService _service;
    private readonly Account _bank = new() { Name = "Bank", Currency = Currency.EUR };
    private readonly Account _yen = new() { Name = "Yen", Currency = Currency.JPY };

    public SavingsServiceTests()
    {
        var clock = new FixedTimeProvider(Now);
        _service = new SavingsService(
            _database,
            TestServices.CreateExchangeRateService(_database, clock),
            new UserClock(clock, new SettingsService(_database)));

        using var context = _database.CreateDbContext();
        context.Accounts.AddRange(_bank, _yen);
        context.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task GetOverviewAsync_MixedCurrencies_ConvertsAtLatestStoredRate()
    {
        await AddAsync(Rate(Today.AddDays(-1), 160m));
        await AddAsync(Snapshot(_bank, Today, 100m), Snapshot(_yen, Today, 8_000m));

        var overview = await GetOverviewAsync();

        Assert.Equal(new Money(150m, Currency.EUR), overview.Current.Total(Currency.EUR));
        Assert.Equal(new Money(24_000m, Currency.JPY), overview.Current.Total(Currency.JPY));
        Assert.Equal(new RateLookup(160m, RateSource.Live, Today.AddDays(-1)), overview.Current.Rate);
    }

    [Fact]
    public async Task GetOverviewAsync_AccountWithoutSnapshot_IsLeftOutOfTotal()
    {
        await AddAsync(Snapshot(_bank, Today, 100m));

        var overview = await GetOverviewAsync();

        Assert.Equal(new Money(100m, Currency.EUR), overview.Current.Total(Currency.EUR));
        Assert.Null(Assert.Single(overview.Accounts, item => item.Account.Id == _yen.Id).Latest);
    }

    [Fact]
    public async Task GetOverviewAsync_NoSnapshots_HasNoBalances()
    {
        var overview = await GetOverviewAsync();

        Assert.False(overview.HasBalances);
        Assert.Empty(overview.History);
    }

    [Fact]
    public async Task GetOverviewAsync_SnapshotsAroundToday_UsesLatestAtOrBeforeIt()
    {
        await AddAsync(
            Snapshot(_bank, Today.AddDays(-30), 100m),
            Snapshot(_bank, Today, 200m),
            Snapshot(_bank, Today.AddDays(1), 300m));

        var overview = await GetOverviewAsync();

        Assert.Equal(new Money(200m, Currency.EUR), overview.Current.Total(Currency.EUR));
    }

    [Fact]
    public async Task GetOverviewAsync_InactiveAccount_CountsInHistoryButNotCurrentTotal()
    {
        var closed = new Account { Name = "Closed", Currency = Currency.EUR, Active = false };
        await AddAsync(closed);
        await AddAsync(
            Snapshot(closed, Today.AddDays(-60), 500m),
            Snapshot(_bank, Today.AddDays(-30), 100m),
            Snapshot(closed, Today.AddDays(-10), 0m));

        var overview = await GetOverviewAsync();

        Assert.Equal(new Money(100m, Currency.EUR), overview.Current.Total(Currency.EUR));
        Assert.Equal(
            [500m, 600m, 100m],
            overview.History.Select(point => point.Total(Currency.EUR).Amount));
    }

    [Fact]
    public async Task GetOverviewAsync_History_UsesRateOfEachDate()
    {
        var first = Today.AddDays(-40);
        await AddAsync(Rate(Today.AddDays(-20), 150m), Rate(Today, 200m));
        await AddAsync(Snapshot(_yen, first, 18_500m), Snapshot(_yen, Today.AddDays(-20), 15_000m));

        var history = (await GetOverviewAsync()).History;

        Assert.Equal([RateSource.Planning, RateSource.Live], history.Select(point => point.Rate.Source));
        Assert.Equal([100m, 100m], history.Select(point => point.Total(Currency.EUR).Amount));
    }

    [Theory]
    [InlineData("250", 25)]
    [InlineData("999.99", 99)]
    [InlineData("1000", 100)]
    [InlineData("1500", 150)]
    [InlineData("-100", -10)]
    public async Task GetOverviewAsync_Goal_ReportsProgress(string balance, int percentage)
    {
        await AddAsync(new SavingsGoal
        {
            Name = "Move",
            Target = new Money(1_000m, Currency.EUR),
            TargetDate = new DateOnly(2027, 2, 28),
        });
        await AddAsync(Snapshot(_bank, Today, decimal.Parse(balance, CultureInfo.InvariantCulture)));

        Assert.Equal(percentage, (await GetOverviewAsync()).GoalPercentage);
    }

    [Fact]
    public async Task SaveBalancesAsync_SeveralAccounts_SavesFilledEntriesInTheirCurrency()
    {
        var empty = new Account { Name = "Empty", Currency = Currency.EUR };
        await AddAsync(empty);

        var result = await SaveBalancesAsync(Today, false, (_bank, -12.5m), (_yen, 0m), (empty, null));

        Assert.True(result.Saved);
        var snapshots = await GetSnapshotsAsync();
        Assert.Equal(2, snapshots.Count);
        Assert.Equal(new Money(-12.5m, Currency.EUR), snapshots.Single(s => s.AccountId == _bank.Id).Balance);
        Assert.Equal(new Money(0m, Currency.JPY), snapshots.Single(s => s.AccountId == _yen.Id).Balance);
    }

    [Fact]
    public async Task SaveBalancesAsync_ExistingDate_SavesNothingUntilConfirmed()
    {
        await AddAsync(Snapshot(_bank, Today, 100m));

        var first = await SaveBalancesAsync(Today, false, (_bank, 200m), (_yen, 500m));

        Assert.Equal(["Bank"], first.Existing);
        Assert.Equal(new Money(100m, Currency.EUR), Assert.Single(await GetSnapshotsAsync()).Balance);

        var second = await SaveBalancesAsync(Today, true, (_bank, 200m), (_yen, 500m));

        Assert.True(second.Saved);
        var snapshots = await GetSnapshotsAsync();
        Assert.Equal(2, snapshots.Count);
        Assert.Equal(new Money(200m, Currency.EUR), snapshots.Single(s => s.AccountId == _bank.Id).Balance);
    }

    [Theory]
    [InlineData(1, "10")]
    [InlineData(0, null)]
    [InlineData(0, "10.5")]
    public async Task SaveBalancesAsync_InvalidInput_ReturnsErrorAndSavesNothing(int daysAhead, string? yenBalance)
    {
        decimal? balance = yenBalance is null ? null : decimal.Parse(yenBalance, CultureInfo.InvariantCulture);

        var result = await SaveBalancesAsync(Today.AddDays(daysAhead), false, (_yen, balance));

        Assert.NotEmpty(result.Errors);
        Assert.Empty(await GetSnapshotsAsync());
    }

    [Fact]
    public async Task UpdateAccountAsync_CurrencyWithSnapshots_IsRejected()
    {
        await AddAsync(Snapshot(_bank, Today, 100m));

        var errors = await _service.UpdateAccountAsync(
            _bank.Id,
            new AccountInput { Name = "Bank", Currency = Currency.JPY },
            CancellationToken.None);

        Assert.Equal(nameof(AccountInput.Currency), Assert.Single(errors).Field);
    }

    [Fact]
    public async Task UpdateAccountAsync_CurrencyWithoutSnapshots_IsChanged()
    {
        var errors = await _service.UpdateAccountAsync(
            _bank.Id,
            new AccountInput { Name = " Savings ", Currency = Currency.JPY, Type = AccountType.Investment },
            CancellationToken.None);

        Assert.Empty(errors);
        var account = (await GetOverviewAsync()).Accounts.Single(item => item.Account.Id == _bank.Id).Account;
        Assert.Equal(("Savings", Currency.JPY, AccountType.Investment), (account.Name, account.Currency, account.Type));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" bank ")]
    public async Task AddAccountAsync_MissingOrTakenName_IsRejected(string name)
    {
        var errors = await _service.AddAccountAsync(new AccountInput { Name = name }, CancellationToken.None);

        Assert.Equal(nameof(AccountInput.Name), Assert.Single(errors).Field);
    }

    [Fact]
    public async Task SaveGoalAsync_SecondSave_ReplacesTheGoal()
    {
        var input = new SavingsGoalInput { Name = "Move", Target = 100m, TargetDate = Today };
        await _service.SaveGoalAsync(input, CancellationToken.None);
        input.Target = 200m;

        var errors = await _service.SaveGoalAsync(input, CancellationToken.None);

        Assert.Empty(errors);
        await using var context = _database.CreateDbContext();
        Assert.Equal(new Money(200m, Currency.EUR), (await context.SavingsGoals.SingleAsync()).Target);
    }

    [Fact]
    public async Task SaveGoalAsync_NoNameTargetOrDate_ReturnsAnErrorForEach()
    {
        var errors = await _service.SaveGoalAsync(new SavingsGoalInput(), CancellationToken.None);

        Assert.Equal(
            [nameof(SavingsGoalInput.Name), nameof(SavingsGoalInput.Target), nameof(SavingsGoalInput.TargetDate)],
            errors.Select(error => error.Field));
    }

    private static ExchangeRate Rate(DateOnly date, decimal eurJpy) =>
        new() { Date = date, EurJpy = eurJpy, FetchedAt = Now };

    private static BalanceSnapshot Snapshot(Account account, DateOnly date, decimal balance) =>
        new() { AccountId = account.Id, Date = date, Balance = new Money(balance, account.Currency) };

    private async Task AddAsync(params object[] entities)
    {
        await using var context = _database.CreateDbContext();
        context.AddRange(entities);
        await context.SaveChangesAsync();
    }

    private async Task<List<BalanceSnapshot>> GetSnapshotsAsync()
    {
        await using var context = _database.CreateDbContext();
        return await context.BalanceSnapshots.ToListAsync();
    }

    private Task<SavingsOverview> GetOverviewAsync() => _service.GetOverviewAsync(CancellationToken.None);

    private Task<BalancesResult> SaveBalancesAsync(
        DateOnly date,
        bool replace,
        params (Account Account, decimal? Balance)[] entries) =>
        _service.SaveBalancesAsync(
            new BalancesInput
            {
                Date = date,
                Entries = entries
                    .Select(entry => new BalanceEntry { AccountId = entry.Account.Id, Balance = entry.Balance })
                    .ToList(),
            },
            replace,
            CancellationToken.None);
}
