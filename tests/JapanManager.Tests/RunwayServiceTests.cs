using JapanManager.Web.Features.Budget;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Features.Savings;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Services;

namespace JapanManager.Tests;

public sealed class RunwayServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2027, 1, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2027, 1, 15);
    private static readonly DateOnly PeriodStart = new(2026, 10, 1);

    private readonly TestDatabase _database = new();
    private readonly RunwayService _service;
    private readonly Account _account = new() { Name = "Yen", Currency = Currency.JPY };
    private readonly Category _category = new() { Name = "Food", SortOrder = 1 };

    public RunwayServiceTests()
    {
        var clock = new FixedTimeProvider(Now);
        var settingsService = new SettingsService(_database);
        var userClock = new UserClock(clock, settingsService);
        _service = new RunwayService(
            _database,
            new SavingsService(_database, TestServices.CreateExchangeRateService(_database, clock), userClock),
            new BudgetService(_database, settingsService, clock),
            userClock);

        using var context = _database.CreateDbContext();
        context.Accounts.Add(_account);
        context.Categories.Add(_category);
        context.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task GetAsync_ThreeFullMonths_UsesAverageSpendingRoundedDown()
    {
        await SaveBalanceAsync(299_999m);
        await AddAsync(
            Paid(PeriodStart, 90_000m),
            Paid(new DateOnly(2026, 11, 30), 100_000m),
            Paid(new DateOnly(2026, 12, 31), 110_000m));

        var runway = await GetAsync();

        Assert.Equal(new Runway(true, RunwayBasis.Spending, PeriodStart, 2.9m), runway);
    }

    [Fact]
    public async Task GetAsync_CurrentAndEarlierMonths_AreExcludedFromAverage()
    {
        await SaveBalanceAsync(100_000m);
        await AddAsync(
            Paid(new DateOnly(2026, 9, 30), 900_000m),
            Paid(PeriodStart, 30_000m),
            Paid(new DateOnly(2027, 1, 1), 900_000m));

        Assert.Equal(10m, (await GetAsync()).Months);
    }

    [Fact]
    public async Task GetAsync_RelocationPlannedAndSkippedExpenses_AreExcluded()
    {
        await SaveBalanceAsync(100_000m);
        var relocation = Paid(PeriodStart, 500_000m);
        relocation.Bucket = ExpenseBucket.Relocation;
        await AddAsync(
            Paid(PeriodStart, 30_000m),
            relocation,
            Unpaid(new DateOnly(2026, 11, 1), ExpenseStatus.Planned),
            Unpaid(new DateOnly(2026, 11, 2), ExpenseStatus.Skipped));

        Assert.Equal(10m, (await GetAsync()).Months);
    }

    [Fact]
    public async Task GetAsync_FirstExpenseAfterPeriodStart_UsesThisMonthsBudgets()
    {
        await SaveBalanceAsync(100_000m);
        await AddAsync(Paid(PeriodStart.AddDays(1), 900_000m), Budget(new DateOnly(2026, 11, 1), 40_000m));

        var runway = await GetAsync();

        Assert.Equal(RunwayBasis.Budgets, runway.Basis);
        Assert.Equal(2.5m, runway.Months);
    }

    [Fact]
    public async Task GetAsync_OlderRelocationExpense_DoesNotMakeDataSufficient()
    {
        await SaveBalanceAsync(100_000m);
        var relocation = Paid(PeriodStart, 500_000m);
        relocation.Bucket = ExpenseBucket.Relocation;
        await AddAsync(relocation, Budget(Today.FirstOfMonth(), 50_000m));

        Assert.Equal(RunwayBasis.Budgets, (await GetAsync()).Basis);
    }

    [Fact]
    public async Task GetAsync_NoSpendingOrBudgets_HasNoMonths()
    {
        await SaveBalanceAsync(100_000m);

        var runway = await GetAsync();

        Assert.True(runway.HasBalances);
        Assert.Null(runway.Months);
    }

    [Fact]
    public async Task GetAsync_NothingSpentInThePeriod_HasNoMonths()
    {
        await SaveBalanceAsync(100_000m);
        await AddAsync(Paid(new DateOnly(2026, 8, 1), 30_000m), Budget(Today.FirstOfMonth(), 50_000m));

        var runway = await GetAsync();

        Assert.Equal(RunwayBasis.Spending, runway.Basis);
        Assert.Null(runway.Months);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5_000)]
    public async Task GetAsync_NoSavingsLeft_IsZeroMonths(int balance)
    {
        await SaveBalanceAsync(balance);
        await AddAsync(Budget(Today.FirstOfMonth(), 50_000m));

        Assert.Equal(0m, (await GetAsync()).Months);
    }

    [Fact]
    public async Task GetAsync_NoBalances_SaysSo()
    {
        await AddAsync(Budget(Today.FirstOfMonth(), 50_000m));

        Assert.False((await GetAsync()).HasBalances);
    }

    private Expense Paid(DateOnly date, decimal yen) => new()
    {
        Description = "Paid",
        CategoryId = _category.Id,
        Bucket = ExpenseBucket.Living,
        Status = ExpenseStatus.Paid,
        Date = date,
        Actual = new Money(yen, Currency.JPY),
        RateEurJpy = 160m,
        CreatedAt = Now,
    };

    private Expense Unpaid(DateOnly date, ExpenseStatus status) => new()
    {
        Description = "Unpaid",
        CategoryId = _category.Id,
        Bucket = ExpenseBucket.Living,
        Status = status,
        Date = date,
        Planned = new Money(700_000m, Currency.JPY),
        CreatedAt = Now,
    };

    private MonthlyBudget Budget(DateOnly month, decimal yen) => new()
    {
        CategoryId = _category.Id,
        Month = month,
        Amount = new Money(yen, Currency.JPY),
        CreatedAt = Now,
    };

    private Task SaveBalanceAsync(decimal yen) => AddAsync(new BalanceSnapshot
    {
        AccountId = _account.Id,
        Date = Today,
        Balance = new Money(yen, Currency.JPY),
    });

    private async Task AddAsync(params object[] entities)
    {
        await using var context = _database.CreateDbContext();
        context.AddRange(entities);
        await context.SaveChangesAsync();
    }

    private Task<Runway> GetAsync() => _service.GetAsync(CancellationToken.None);
}
