using System.Globalization;
using JapanManager.Web.Features.Budget;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace JapanManager.Tests;

public sealed class BudgetServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2027, 4, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly March = new(2027, 3, 1);
    private static readonly DateOnly April = new(2027, 4, 1);
    private static readonly DateOnly May = new(2027, 5, 1);
    private static readonly DateOnly June = new(2027, 6, 1);

    private readonly BeforeNextSave _beforeNextSave = new();
    private readonly TestDatabase _database;
    private readonly Category _food = new() { Name = "Food", SortOrder = 1 };
    private readonly Category _gym = new() { Name = "Gym", SortOrder = 2 };
    private readonly BudgetService _service;

    public BudgetServiceTests()
    {
        _database = new TestDatabase(_beforeNextSave);
        _service = ServiceAt(Now);

        using var context = _database.CreateDbContext();
        context.Categories.AddRange(_food, _gym);
        context.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task GetFundAsync_PlannedPaidAndUnplannedInBothCurrencies_GivesTotals()
    {
        await SaveFundAsync(10_000m, Currency.EUR);
        await AddAsync(
            Planned(Eur(900m)),
            Planned(Jpy(18_500m)),
            Paid(Jpy(40_000m), rate: 160m, planned: Jpy(37_000m)),
            Paid(Eur(50m), rate: 160m));

        var fund = await _service.GetFundAsync(CancellationToken.None);

        // Planned amounts use the planning rate of 185, and paid ones the saved rate of 160.
        Assert.Equal(Eur(1_200m), fund.PlannedTotal(Currency.EUR));
        Assert.Equal(Eur(300m), fund.Paid(Currency.EUR));
        Assert.Equal(Eur(1_000m), fund.RemainingPlanned(Currency.EUR));
        Assert.Equal(Eur(8_700m), fund.Left(Currency.EUR));

        Assert.Equal(Jpy(222_000m), fund.PlannedTotal(Currency.JPY));
        Assert.Equal(Jpy(48_000m), fund.Paid(Currency.JPY));
        Assert.Equal(Jpy(185_000m), fund.RemainingPlanned(Currency.JPY));
        Assert.Equal(Jpy(1_617_000m), fund.Left(Currency.JPY));
    }

    [Fact]
    public async Task GetFundAsync_LivingAndSkippedExpenses_AreExcluded()
    {
        await SaveFundAsync(1_000m, Currency.EUR);
        await AddAsync(
            Planned(Eur(1m), ExpenseBucket.Living),
            Paid(Eur(2m), bucket: ExpenseBucket.Living),
            Skipped(Eur(4m), ExpenseBucket.Relocation));

        var fund = await _service.GetFundAsync(CancellationToken.None);

        Assert.Equal(Eur(0m), fund.PlannedTotal(Currency.EUR));
        Assert.Equal(Eur(0m), fund.Paid(Currency.EUR));
        Assert.Equal(Eur(1_000m), fund.Left(Currency.EUR));
    }

    [Fact]
    public async Task GetFundAsync_NoStartingAmount_HasTotalsButNothingLeft()
    {
        await AddAsync(Planned(Eur(900m)));

        var fund = await _service.GetFundAsync(CancellationToken.None);

        Assert.Null(fund.StartingAmount);
        Assert.Null(fund.Left(Currency.EUR));
        Assert.Equal(Eur(900m), fund.RemainingPlanned(Currency.EUR));
    }

    [Fact]
    public async Task GetFundAsync_CostsAboveFund_IsNegative()
    {
        await SaveFundAsync(100m, Currency.EUR);
        await AddAsync(Planned(Eur(150m)));

        Assert.Equal(Eur(-50m), (await _service.GetFundAsync(CancellationToken.None)).Left(Currency.EUR));
    }

    [Fact]
    public async Task SaveFundAsync_SavedTwice_ReplacesAmount()
    {
        await SaveFundAsync(100m, Currency.EUR);
        await SaveFundAsync(5_000m, Currency.JPY);

        Assert.Equal(Jpy(5_000m), (await _service.GetFundAsync(CancellationToken.None)).StartingAmount);
        await using var context = _database.CreateDbContext();
        Assert.Equal(1, await context.RelocationFunds.CountAsync());
    }

    [Fact]
    public async Task SaveFundAsync_AnotherTabSavesFirst_ReplacesItsAmount()
    {
        _beforeNextSave.Action = () => SaveFundAsync(100m, Currency.EUR);

        await SaveFundAsync(200m, Currency.EUR);

        Assert.Null(_beforeNextSave.Action);
        Assert.Equal(Eur(200m), (await _service.GetFundAsync(CancellationToken.None)).StartingAmount);
    }

    [Theory]
    [InlineData(null, Currency.EUR)]
    [InlineData("0", Currency.EUR)]
    [InlineData("-1", Currency.EUR)]
    [InlineData("1.5", Currency.JPY)]
    public async Task SaveFundAsync_InvalidAmount_SavesNothing(string? amount, Currency currency)
    {
        var errors = await _service.SaveFundAsync(
            new RelocationFundInput { Amount = Decimal(amount), Currency = currency },
            CancellationToken.None);

        Assert.Equal(nameof(RelocationFundInput.Amount), Assert.Single(errors).Field);
        Assert.Null((await _service.GetFundAsync(CancellationToken.None)).StartingAmount);
    }

    [Fact]
    public async Task GetMonthAsync_BudgetChangedInMay_CarriesForwardAndLeavesAprilAlone()
    {
        await SaveBudgetAsync(_food, April, 60_000m);
        await SaveBudgetAsync(_food, May, 70_000m);

        Assert.Null(await BudgetAsync(_food, March));
        Assert.Equal(Jpy(60_000m), await BudgetAsync(_food, April));
        Assert.Equal(Jpy(70_000m), await BudgetAsync(_food, May));
        Assert.Equal(Jpy(70_000m), await BudgetAsync(_food, June));
        Assert.Equal(Jpy(70_000m), await BudgetAsync(_food, new DateOnly(2028, 1, 1)));
        await using var context = _database.CreateDbContext();
        Assert.Equal(2, await context.MonthlyBudgets.CountAsync());
    }

    [Fact]
    public async Task GetMonthAsync_EarlierMonthChangedLater_StopsAtNextEntry()
    {
        await SaveBudgetAsync(_food, June, 70_000m);
        await SaveBudgetAsync(_food, April, 60_000m);

        Assert.Equal(Jpy(60_000m), await BudgetAsync(_food, May));
        Assert.Equal(Jpy(70_000m), await BudgetAsync(_food, June));
    }

    [Fact]
    public async Task GetMonthAsync_BudgetOfZero_EndsCarryForward()
    {
        await SaveBudgetAsync(_food, April, 60_000m);
        await SaveBudgetAsync(_food, May, 0m);

        var june = await ItemAsync(_food, June);

        Assert.Equal(Jpy(0m), june.Budget?.Amount);
        Assert.Equal(BudgetLevel.Normal, june.Level);
        Assert.Null(june.Percentage);
        Assert.Equal(0, june.BarPercentage);
        Assert.False(june.IsSpentWithZeroBudget);
    }

    [Fact]
    public async Task GetMonthAsync_SpendingWithBudgetOfZero_IsRedWithoutPercentage()
    {
        await SaveBudgetAsync(_food, April, 0m);
        await AddAsync(Paid(Jpy(1m), bucket: ExpenseBucket.Living));

        var item = await ItemAsync(_food, April);

        Assert.Equal(BudgetLevel.Red, item.Level);
        Assert.Null(item.Percentage);
        Assert.Equal(100, item.BarPercentage);
        Assert.True(item.IsSpentWithZeroBudget);
        Assert.Equal(Jpy(-1m), item.Remaining);
    }

    [Fact]
    public async Task GetMonthAsync_SpentAndPlanned_AreSeparateAndBothReduceRemaining()
    {
        await SaveBudgetAsync(_food, April, 1_000m);
        await AddAsync(
            Paid(Jpy(300m), bucket: ExpenseBucket.Living),
            Planned(Jpy(500m), ExpenseBucket.Living));

        var item = await ItemAsync(_food, April);

        Assert.Equal(Jpy(300m), item.Spent(Currency.JPY));
        Assert.Equal(Jpy(500m), item.Planned(Currency.JPY));
        Assert.Equal(Jpy(200m), item.Remaining);
        Assert.Equal(30, item.Percentage);
        Assert.Equal(BudgetLevel.Normal, item.Level);
    }

    [Fact]
    public async Task GetMonthAsync_RelocationAndSkippedExpenses_AreExcluded()
    {
        await SaveBudgetAsync(_food, April, 1_000m);
        await AddAsync(
            Paid(Jpy(1m)),
            Planned(Jpy(2m)),
            Skipped(Jpy(4m), ExpenseBucket.Living));

        Assert.Equal(Jpy(1_000m), (await ItemAsync(_food, April)).Remaining);
    }

    [Fact]
    public async Task GetMonthAsync_ExpensesAroundMonthEnds_CountsOnlyThatMonth()
    {
        await AddAsync(
            Paid(Jpy(1m), bucket: ExpenseBucket.Living, date: new DateOnly(2027, 3, 31)),
            Paid(Jpy(2m), bucket: ExpenseBucket.Living, date: new DateOnly(2027, 4, 1)),
            Paid(Jpy(4m), bucket: ExpenseBucket.Living, date: new DateOnly(2027, 4, 30)),
            Paid(Jpy(8m), bucket: ExpenseBucket.Living, date: new DateOnly(2027, 5, 1)));

        Assert.Equal(Jpy(6m), (await ItemAsync(_food, April)).Spent(Currency.JPY));
    }

    [Fact]
    public async Task GetMonthAsync_SpendingWithoutBudget_IsListedWithoutBudget()
    {
        await AddAsync(Paid(Jpy(500m), bucket: ExpenseBucket.Living));

        var month = await _service.GetMonthAsync(April, CancellationToken.None);

        var item = Assert.Single(month.Items);
        Assert.Equal(_food.Id, item.Category.Id);
        Assert.Null(item.Budget);
        Assert.Null(item.Remaining);
        Assert.Null(item.Percentage);
        Assert.Equal(_gym.Id, Assert.Single(month.OtherCategories).Id);
    }

    [Theory]
    [InlineData("79.99", 79, BudgetLevel.Normal)]
    [InlineData("80", 80, BudgetLevel.Amber)]
    [InlineData("99.99", 99, BudgetLevel.Amber)]
    [InlineData("100", 100, BudgetLevel.Red)]
    [InlineData("150", 150, BudgetLevel.Red)]
    public async Task GetMonthAsync_SpentShare_SetsLevelAndRoundsPercentageDown(
        string spent,
        int percentage,
        BudgetLevel level)
    {
        await SaveBudgetAsync(_food, April, 100m, Currency.EUR);
        await AddAsync(Paid(Eur(decimal.Parse(spent, CultureInfo.InvariantCulture)), bucket: ExpenseBucket.Living));

        var item = await ItemAsync(_food, April);

        Assert.Equal(percentage, item.Percentage);
        Assert.Equal(Math.Min(percentage, 100), item.BarPercentage);
        Assert.Equal(level, item.Level);
    }

    [Fact]
    public async Task GetMonthAsync_MixedCurrencies_ComparesInBudgetCurrencyAndTotalsInRequestedOne()
    {
        await SaveBudgetAsync(_food, April, 18_500m);
        await SaveBudgetAsync(_gym, April, 50m, Currency.EUR);
        await AddAsync(
            Paid(Jpy(8_000m), rate: 160m, bucket: ExpenseBucket.Living),
            Paid(Eur(10m), rate: 160m, bucket: ExpenseBucket.Living),
            Planned(Eur(20m), ExpenseBucket.Living));

        var month = await _service.GetMonthAsync(April, CancellationToken.None);

        // 18,500 - 8,000 - 10 x 160 - 20 x 185
        Assert.Equal(Jpy(5_200m), month.Items[0].Remaining);
        Assert.Equal(51, month.Items[0].Percentage);
        Assert.Equal(Eur(150m), month.Budget(Currency.EUR));
        Assert.Equal(Eur(60m), month.Spent(Currency.EUR));
        Assert.Equal(Eur(20m), month.Planned(Currency.EUR));
        Assert.Equal(Eur(70m), month.Remaining(Currency.EUR));
    }

    [Fact]
    public async Task SaveMonthlyBudgetAsync_EachChange_AddsHistoryWithAmountThatApplied()
    {
        await SaveBudgetAsync(_food, April, 60_000m);
        await ServiceAt(Now.AddDays(1)).SaveMonthlyBudgetAsync(Input(_food, May, 70_000m, " Moved "), CancellationToken.None);
        await ServiceAt(Now.AddDays(2)).SaveMonthlyBudgetAsync(Input(_food, May, 65_000m), CancellationToken.None);
        await SaveBudgetAsync(_gym, April, 9_000m);

        var history = await _service.GetHistoryAsync(_food.Id, CancellationToken.None);

        Assert.Equal(
            [
                (May, Jpy(70_000m), Jpy(65_000m), null, Now.AddDays(2)),
                (May, Jpy(60_000m), Jpy(70_000m), "Moved", Now.AddDays(1)),
                (April, null, Jpy(60_000m), null, Now),
            ],
            history.Select(change =>
                (change.Month, change.OldAmount, change.NewAmount, change.Reason, change.ChangedAt)));
        Assert.Null((await ItemAsync(_food, May)).Budget?.Reason);
    }

    [Fact]
    public async Task SaveMonthlyBudgetAsync_SameAmountAndReasonForSameMonth_DoesNothing()
    {
        await SaveBudgetAsync(_food, April, 60_000m, reason: "Estimate");

        await SaveBudgetAsync(_food, April, 60_000m, reason: " Estimate ");

        Assert.Single(await _service.GetHistoryAsync(_food.Id, CancellationToken.None));
    }

    [Fact]
    public async Task SaveMonthlyBudgetAsync_CarriedForwardAmount_IsKeptWhenEarlierMonthChanges()
    {
        await SaveBudgetAsync(_food, April, 60_000m);
        await SaveBudgetAsync(_food, June, 60_000m);

        await SaveBudgetAsync(_food, May, 40_000m);

        Assert.Equal(Jpy(40_000m), await BudgetAsync(_food, May));
        Assert.Equal(Jpy(60_000m), await BudgetAsync(_food, June));
        Assert.Equal(3, (await _service.GetHistoryAsync(_food.Id, CancellationToken.None)).Count);
    }

    [Theory]
    [InlineData("Checked", "Checked")]
    [InlineData(" ", null)]
    [InlineData(null, null)]
    public async Task SaveMonthlyBudgetAsync_OnlyReasonChanged_ReplacesItAndAddsHistory(string? reason, string? expected)
    {
        await SaveBudgetAsync(_food, April, 60_000m, reason: "Estimate");

        await SaveBudgetAsync(_food, April, 60_000m, reason: reason);

        Assert.Equal(expected, (await ItemAsync(_food, April)).Budget?.Reason);
        Assert.Equal(2, (await _service.GetHistoryAsync(_food.Id, CancellationToken.None)).Count);
    }

    [Fact]
    public async Task SaveMonthlyBudgetAsync_AnotherTabSavesFirst_UpdatesItsEntry()
    {
        _beforeNextSave.Action = () => SaveBudgetAsync(_food, April, 50_000m);

        await SaveBudgetAsync(_food, April, 60_000m);

        Assert.Null(_beforeNextSave.Action);
        Assert.Equal(Jpy(60_000m), await BudgetAsync(_food, April));
        Assert.Equal(
            new HashSet<(Money?, Money)> { (null, Jpy(50_000m)), (Jpy(50_000m), Jpy(60_000m)) },
            (await _service.GetHistoryAsync(_food.Id, CancellationToken.None))
            .Select(change => (change.OldAmount, change.NewAmount))
            .ToHashSet());
    }

    [Theory]
    [InlineData(null, nameof(MonthlyBudgetInput.Amount))]
    [InlineData("-1", nameof(MonthlyBudgetInput.Amount))]
    [InlineData("0.5", nameof(MonthlyBudgetInput.Amount))]
    public async Task SaveMonthlyBudgetAsync_InvalidAmount_SavesNothing(string? amount, string field)
    {
        var errors = await _service.SaveMonthlyBudgetAsync(
            Input(_food, April, Decimal(amount)),
            CancellationToken.None);

        Assert.Equal(field, Assert.Single(errors).Field);
        Assert.Empty(await _service.GetHistoryAsync(_food.Id, CancellationToken.None));
    }

    [Fact]
    public async Task SaveMonthlyBudgetAsync_UnknownCategoryOrNotFirstOfMonth_IsRejected()
    {
        var errors = await _service.SaveMonthlyBudgetAsync(
            new MonthlyBudgetInput { CategoryId = Guid.NewGuid(), Month = new DateOnly(2027, 4, 2), Amount = 1m },
            CancellationToken.None);

        Assert.Equal(
            [nameof(MonthlyBudgetInput.Month), nameof(MonthlyBudgetInput.CategoryId)],
            errors.Select(error => error.Field));
    }

    [Fact]
    public async Task CategoryDeleteAsync_CategoryWithBudget_IsBlocked()
    {
        await SaveBudgetAsync(_food, April, 0m);

        var errors = await new CategoryService(_database).DeleteAsync(_food.Id, CancellationToken.None);

        Assert.Single(errors);
        await using var context = _database.CreateDbContext();
        Assert.Equal(2, await context.Categories.CountAsync());
    }

    [Fact]
    public async Task CategoryDeleteAsync_CategoryWithBudgetAndExpenses_GivesBudgetAsReason()
    {
        await SaveBudgetAsync(_food, April, 1_000m);
        await AddAsync(Planned(Jpy(500m), ExpenseBucket.Living));

        var errors = await new CategoryService(_database).DeleteAsync(_food.Id, CancellationToken.None);

        Assert.Contains("monthly budget", Assert.Single(errors).Message);
    }

    private static Money Eur(decimal amount) => new(amount, Currency.EUR);

    private static Money Jpy(decimal amount) => new(amount, Currency.JPY);

    private static decimal? Decimal(string? value) =>
        value is null ? null : decimal.Parse(value, CultureInfo.InvariantCulture);

    private static MonthlyBudgetInput Input(
        Category category,
        DateOnly month,
        decimal? amount,
        string? reason = null,
        Currency currency = Currency.JPY) =>
        new() { CategoryId = category.Id, Month = month, Amount = amount, Reason = reason, Currency = currency };

    private BudgetService ServiceAt(DateTimeOffset now) =>
        new(_database, new SettingsService(_database), new FixedTimeProvider(now));

    private Expense Planned(Money amount, ExpenseBucket bucket = ExpenseBucket.Relocation) =>
        Expense(ExpenseStatus.Planned, bucket, planned: amount);

    private Expense Skipped(Money amount, ExpenseBucket bucket) =>
        Expense(ExpenseStatus.Skipped, bucket, planned: amount);

    private Expense Paid(
        Money amount,
        decimal rate = 160m,
        Money? planned = null,
        ExpenseBucket bucket = ExpenseBucket.Relocation,
        DateOnly? date = null)
    {
        var expense = Expense(ExpenseStatus.Paid, bucket, planned);
        expense.Actual = amount;
        expense.RateEurJpy = rate;
        expense.Date = date ?? expense.Date;
        return expense;
    }

    private Expense Expense(ExpenseStatus status, ExpenseBucket bucket, Money? planned) =>
        new()
        {
            Description = "Test",
            Date = new DateOnly(2027, 4, 5),
            CategoryId = _food.Id,
            Bucket = bucket,
            Status = status,
            Planned = planned,
            CreatedAt = Now,
        };

    private async Task AddAsync(params Expense[] expenses)
    {
        await using var context = _database.CreateDbContext();
        context.Expenses.AddRange(expenses);
        await context.SaveChangesAsync();
    }

    private async Task SaveFundAsync(decimal amount, Currency currency) =>
        Assert.Empty(await _service.SaveFundAsync(
            new RelocationFundInput { Amount = amount, Currency = currency },
            CancellationToken.None));

    private async Task SaveBudgetAsync(
        Category category,
        DateOnly month,
        decimal amount,
        Currency currency = Currency.JPY,
        string? reason = null) =>
        Assert.Empty(await _service.SaveMonthlyBudgetAsync(
            Input(category, month, amount, reason, currency),
            CancellationToken.None));

    private async Task<CategoryBudget> ItemAsync(Category category, DateOnly month) =>
        (await _service.GetMonthAsync(month, CancellationToken.None)).Items
        .Single(item => item.Category.Id == category.Id);

    private async Task<Money?> BudgetAsync(Category category, DateOnly month) =>
        (await _service.GetMonthAsync(month, CancellationToken.None)).Items
        .SingleOrDefault(item => item.Category.Id == category.Id)?.Budget?.Amount;

    // Runs once, between a save reading the existing rows and writing its own.
    private sealed class BeforeNextSave : SaveChangesInterceptor
    {
        public Func<Task>? Action { get; set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (Action is { } action)
            {
                Action = null;
                await action();
            }

            return result;
        }
    }
}
