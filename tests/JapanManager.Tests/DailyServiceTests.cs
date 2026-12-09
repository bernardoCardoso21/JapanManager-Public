using System.Globalization;
using JapanManager.Web.Features.Budget;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Tests;

public sealed class DailyServiceTests : IDisposable
{
    private static readonly DateOnly April = new(2027, 4, 1);
    private static readonly DateOnly April10 = new(2027, 4, 10);

    private readonly TestDatabase _database = new();
    private readonly Category _food = new() { Name = "Food", SortOrder = 1, CountsTowardDaily = true };
    private readonly Category _rent = new() { Name = "Rent", SortOrder = 2 };
    private readonly Category _transport = new() { Name = "Transport", SortOrder = 3, CountsTowardDaily = true };

    public DailyServiceTests()
    {
        using var context = _database.CreateDbContext();
        context.Categories.AddRange(_food, _rent, _transport);
        context.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Allowance_NothingSpentOnFirstDay_DividesBudgetByWholeMonth()
    {
        await AddBudgetAsync(_food, Jpy(80_120m));
        await AddBudgetAsync(_transport, Jpy(20_000m));
        await AddBudgetAsync(_rent, Jpy(50_000m));

        var summary = await GetAsync(April);

        Assert.Equal(Jpy(3_337m), summary.Allowance(Currency.JPY));
        Assert.Equal(BudgetLevel.Normal, summary.Level(Currency.JPY));
        Assert.Null(summary.Overspent(Currency.JPY));
    }

    [Fact]
    public async Task Allowance_SpendingBeforeToday_LowersIt()
    {
        await AddBudgetAsync(_food, Jpy(30_000m));
        await AddAsync(Paid(Jpy(9_000m), April10.AddDays(-1)));

        // 21,000 over the 21 days from 10 to 30 April.
        Assert.Equal(Jpy(1_000m), (await GetAsync(April10)).Allowance(Currency.JPY));
    }

    [Fact]
    public async Task Allowance_SpendingToday_AffectsOnlyTomorrow()
    {
        await AddBudgetAsync(_food, Jpy(21_000m));
        await AddAsync(Paid(Jpy(5_000m), April10));

        var today = await GetAsync(April10);
        var tomorrow = await GetAsync(April10.AddDays(1));

        Assert.Equal(Jpy(1_000m), today.Allowance(Currency.JPY));
        Assert.Equal(Jpy(5_000m), today.SpentToday(Currency.JPY));
        Assert.Equal(Jpy(800m), tomorrow.Allowance(Currency.JPY));
        Assert.Equal(Jpy(0m), tomorrow.SpentToday(Currency.JPY));
    }

    [Fact]
    public async Task Allowance_LastDayOfMonth_IsEverythingLeft()
    {
        await AddBudgetAsync(_food, Jpy(30_000m));
        await AddAsync(Paid(Jpy(28_766m), April10));

        Assert.Equal(Jpy(1_234m), (await GetAsync(new DateOnly(2027, 4, 30))).Allowance(Currency.JPY));
    }

    [Fact]
    public async Task Allowance_MonthOverspent_IsZeroWithOverspentAmountIncludingToday()
    {
        await AddBudgetAsync(_food, Jpy(1_000m));
        await AddAsync(Paid(Jpy(1_500m), April), Paid(Jpy(200m), April10));

        var summary = await GetAsync(April10);

        Assert.Equal(Jpy(0m), summary.Allowance(Currency.JPY));
        Assert.Equal(Jpy(700m), summary.Overspent(Currency.JPY));
        Assert.Equal(BudgetLevel.Red, summary.Level(Currency.JPY));
    }

    [Fact]
    public async Task Allowance_BudgetUsedUpExactly_IsZeroWithoutOverspending()
    {
        await AddBudgetAsync(_food, Jpy(1_000m));
        await AddAsync(Paid(Jpy(1_000m), April));

        var summary = await GetAsync(April10);

        Assert.Equal(Jpy(0m), summary.Allowance(Currency.JPY));
        Assert.Null(summary.Overspent(Currency.JPY));
        Assert.Equal(BudgetLevel.Normal, summary.Level(Currency.JPY));
    }

    [Fact]
    public async Task Allowance_NoDailyBudget_IsMissing()
    {
        await AddBudgetAsync(_rent, Jpy(50_000m));
        await AddAsync(Paid(Jpy(500m), April10));

        var summary = await GetAsync(April10);

        Assert.Null(summary.Allowance(Currency.JPY));
        Assert.Null(summary.Overspent(Currency.JPY));
        Assert.Null(summary.Level(Currency.JPY));
        Assert.Equal(Jpy(500m), summary.SpentToday(Currency.JPY));
    }

    [Fact]
    public async Task Allowance_BudgetOfZero_IsZeroAndAnySpendingIsRed()
    {
        await AddBudgetAsync(_food, Jpy(0m));
        await AddAsync(Paid(Jpy(1m), April10));

        var summary = await GetAsync(April10);

        Assert.Equal(Jpy(0m), summary.Allowance(Currency.JPY));
        Assert.Equal(BudgetLevel.Red, summary.Level(Currency.JPY));
    }

    [Theory]
    [InlineData(1_000, BudgetLevel.Normal)]
    [InlineData(1_001, BudgetLevel.Amber)]
    [InlineData(1_200, BudgetLevel.Amber)]
    [InlineData(1_201, BudgetLevel.Red)]
    public async Task Level_AroundLimits_ChangesJustAboveThem(int spent, BudgetLevel expected)
    {
        await AddBudgetAsync(_food, Jpy(30_000m));
        await AddAsync(Paid(Jpy(spent), April));

        Assert.Equal(expected, (await GetAsync(April)).Level(Currency.JPY));
    }

    [Fact]
    public async Task Level_AllowanceRoundedUpForDisplay_ComparesWithExactAllowance()
    {
        await AddBudgetAsync(_food, Jpy(30_020m));
        await AddAsync(Paid(Jpy(1_001m), April));

        var summary = await GetAsync(April);

        // The exact allowance is 1,000.67.
        Assert.Equal(Jpy(1_001m), summary.Allowance(Currency.JPY));
        Assert.Equal(BudgetLevel.Amber, summary.Level(Currency.JPY));
    }

    [Fact]
    public async Task GetAsync_ExpensesThatDoNotCount_AreExcluded()
    {
        await AddBudgetAsync(_food, Jpy(21_000m));
        foreach (var date in new[] { April10.AddDays(-1), April10 })
        {
            await AddAsync(
                Unpaid(ExpenseStatus.Planned, date),
                Unpaid(ExpenseStatus.Skipped, date),
                Paid(Jpy(100m), date, bucket: ExpenseBucket.Relocation),
                Paid(Jpy(100m), date, category: _rent));
        }

        var summary = await GetAsync(April10);

        Assert.Equal(Jpy(1_000m), summary.Allowance(Currency.JPY));
        Assert.Equal(Jpy(0m), summary.SpentToday(Currency.JPY));
        Assert.All(summary.Days(Currency.JPY), day => Assert.Equal(Jpy(0m), day.Spent));
    }

    [Fact]
    public async Task GetAsync_DailyCategoryWithoutBudget_StillCountsAsSpending()
    {
        await AddBudgetAsync(_food, Jpy(30_000m));
        await AddAsync(Paid(Jpy(9_000m), April, category: _transport));

        Assert.Equal(Jpy(1_000m), (await GetAsync(April10)).Allowance(Currency.JPY));
    }

    [Fact]
    public async Task GetAsync_MixedCurrencies_UsesPlanningRateForBudgetsAndSavedRateForSpending()
    {
        await AddBudgetAsync(_food, Eur(200m));
        await AddBudgetAsync(_transport, Jpy(18_500m));
        await AddAsync(
            Paid(Jpy(16_000m), April, rate: 160m),
            Paid(Eur(10m), April10, rate: 160m));

        var summary = await GetAsync(April10);

        // (200 + 18,500 / 185 - 16,000 / 160) / 21 and (200 x 185 + 18,500 - 16,000) / 21
        Assert.Equal(Eur(9.52m), summary.Allowance(Currency.EUR));
        Assert.Equal(Jpy(1_881m), summary.Allowance(Currency.JPY));
        Assert.Equal(Jpy(1_600m), summary.SpentToday(Currency.JPY));
    }

    [Theory]
    [InlineData("Europe/Lisbon", "2027-04-30", 4_000)]
    [InlineData("Asia/Tokyo", "2027-05-01", 1_000)]
    public async Task GetAsync_SameInstantInAnotherTimeZone_CanBeAnotherMonth(
        string timeZoneId,
        string today,
        int allowance)
    {
        await AddBudgetAsync(_food, Jpy(31_000m));
        await AddAsync(Paid(Jpy(27_000m), April10));
        await SaveSettingsAsync(new AppSettings { TimeZoneId = timeZoneId });

        var summary = await ServiceAt(new DateTimeOffset(2027, 4, 30, 15, 30, 0, TimeSpan.Zero))
            .GetAsync(CancellationToken.None);

        Assert.Equal(DateOnly.Parse(today, CultureInfo.InvariantCulture), summary.Today);
        Assert.Equal(Jpy(allowance), summary.Allowance(Currency.JPY));
    }

    [Fact]
    public async Task GetAsync_Categories_AreOnlyDailyOnesInOrder()
    {
        await AddBudgetAsync(_transport, Jpy(1_000m));

        Assert.Equal(["Food", "Transport"], (await GetAsync(April10)).Categories.Select(category => category.Name));
    }

    [Fact]
    public async Task Days_SpendingOnSomeDays_HasOneTotalPerDayOfMonth()
    {
        await AddAsync(
            Paid(Jpy(1m), new DateOnly(2027, 3, 31)),
            Paid(Jpy(2m), April),
            Paid(Jpy(4m), April10),
            Paid(Jpy(8m), April10, category: _transport),
            Paid(Jpy(16m), new DateOnly(2027, 5, 1)));

        var days = (await GetAsync(April10)).Days(Currency.JPY);

        Assert.Equal(Enumerable.Range(0, 30).Select(April.AddDays), days.Select(day => day.Date));
        Assert.Equal(
            [(April, Jpy(2m)), (April10, Jpy(12m))],
            days.Where(day => day.Spent.Amount > 0).Select(day => (day.Date, day.Spent)));
    }

    [Theory]
    [InlineData("2027-03-16", Currency.EUR)]
    [InlineData("2027-03-17", Currency.JPY)]
    public async Task CreateInputAsync_AroundDeparture_ChangesCurrencyOnTheDay(string today, Currency expected)
    {
        await SaveSettingsAsync(new AppSettings { DepartureDate = new DateOnly(2027, 3, 17) });

        var input = await ServiceOn(DateOnly.Parse(today, CultureInfo.InvariantCulture))
            .CreateInputAsync(CancellationToken.None);

        Assert.Equal(expected, input.Currency);
    }

    [Fact]
    public async Task CreateInputAsync_NoDepartureDate_UsesEuro()
    {
        await SaveSettingsAsync(new AppSettings { DepartureDate = null });

        Assert.Equal(Currency.EUR, (await ServiceOn(April10).CreateInputAsync(CancellationToken.None)).Currency);
    }

    [Fact]
    public async Task CreateInputAsync_NoDailyExpenses_UsesCash()
    {
        await AddAsync(
            Paid(Jpy(1m), April10, category: _rent, method: PaymentMethod.BankTransfer),
            Paid(Jpy(1m), April10, bucket: ExpenseBucket.Relocation, method: PaymentMethod.WiseTransfer));

        Assert.Equal(
            PaymentMethod.Cash,
            (await ServiceOn(April10).CreateInputAsync(CancellationToken.None)).PaymentMethod);
    }

    [Fact]
    public async Task CreateInputAsync_SeveralDailyExpenses_UsesMethodOfLatest()
    {
        await AddAsync(
            Paid(Jpy(1m), April10, method: PaymentMethod.IcCard, createdHour: 9),
            Paid(Jpy(1m), April10, method: PaymentMethod.CardRevolut, createdHour: 8),
            Paid(Jpy(1m), April, method: PaymentMethod.CardOther, createdHour: 7));

        Assert.Equal(
            PaymentMethod.IcCard,
            (await ServiceOn(April10).CreateInputAsync(CancellationToken.None)).PaymentMethod);
    }

    [Fact]
    public async Task SaveAsync_WithoutNote_AddsPaidLivingExpenseForToday()
    {
        await using (var context = _database.CreateDbContext())
        {
            context.ExchangeRates.Add(new ExchangeRate { Date = April10, EurJpy = 162.5m });
            await context.SaveChangesAsync();
        }

        await SaveAsync(Input(1_200m));

        var expense = await SingleExpenseAsync();
        Assert.Equal(April10, expense.Date);
        Assert.Equal("Food", expense.Description);
        Assert.Equal(_food.Id, expense.CategoryId);
        Assert.Equal(ExpenseBucket.Living, expense.Bucket);
        Assert.Equal(ExpenseStatus.Paid, expense.Status);
        Assert.Equal(Jpy(1_200m), expense.Actual);
        Assert.Null(expense.Planned);
        Assert.Equal(PaymentMethod.IcCard, expense.PaymentMethod);
        Assert.Equal(162.5m, expense.RateEurJpy);
        Assert.Equal(Jpy(1_200m), (await GetAsync(April10)).SpentToday(Currency.JPY));
    }

    [Fact]
    public async Task SaveAsync_WithNote_UsesItAsDescription()
    {
        var input = Input(1_200m);
        input.Note = " Ramen ";

        await SaveAsync(input);

        Assert.Equal("Ramen", (await SingleExpenseAsync()).Description);
    }

    [Fact]
    public async Task SaveAsync_SameInputTwice_AddsOneExpense()
    {
        var input = Input(1_200m);

        await SaveAsync(input);
        await SaveAsync(input);

        Assert.Equal(Jpy(1_200m), (await SingleExpenseAsync()).Actual);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0")]
    [InlineData("1.5")]
    public async Task SaveAsync_InvalidAmount_ReportsAmountAndSavesNothing(string? amount)
    {
        var input = Input(amount is null ? null : decimal.Parse(amount, CultureInfo.InvariantCulture));

        var errors = await ServiceOn(April10).SaveAsync(input, CancellationToken.None);

        Assert.Equal(nameof(QuickAddInput.Amount), Assert.Single(errors).Field);
        await using var context = _database.CreateDbContext();
        Assert.False(await context.Expenses.AnyAsync());
    }

    [Fact]
    public async Task SaveAsync_NoCategory_ReportsOnlyCategory()
    {
        var input = Input(1_200m);
        input.CategoryId = Guid.Empty;

        var errors = await ServiceOn(April10).SaveAsync(input, CancellationToken.None);

        Assert.Equal(nameof(QuickAddInput.CategoryId), Assert.Single(errors).Field);
    }

    private static Money Eur(decimal amount) => new(amount, Currency.EUR);

    private static Money Jpy(decimal amount) => new(amount, Currency.JPY);

    private QuickAddInput Input(decimal? amount) =>
        new()
        {
            Amount = amount,
            Currency = Currency.JPY,
            CategoryId = _food.Id,
            PaymentMethod = PaymentMethod.IcCard,
        };

    private Expense Paid(
        Money amount,
        DateOnly date,
        decimal rate = 160m,
        Category? category = null,
        ExpenseBucket bucket = ExpenseBucket.Living,
        PaymentMethod method = PaymentMethod.Cash,
        int createdHour = 12) =>
        new()
        {
            Description = "Test",
            Date = date,
            CategoryId = (category ?? _food).Id,
            Bucket = bucket,
            Status = ExpenseStatus.Paid,
            Actual = amount,
            RateEurJpy = rate,
            PaymentMethod = method,
            CreatedAt = new DateTimeOffset(date, new TimeOnly(createdHour, 0), TimeSpan.Zero),
        };

    private Expense Unpaid(ExpenseStatus status, DateOnly date) =>
        new()
        {
            Description = "Test",
            Date = date,
            CategoryId = _food.Id,
            Bucket = ExpenseBucket.Living,
            Status = status,
            Planned = Jpy(100m),
        };

    private DailyService ServiceOn(DateOnly today) =>
        ServiceAt(new DateTimeOffset(today, new TimeOnly(12, 0), TimeSpan.Zero));

    private DailyService ServiceAt(DateTimeOffset now)
    {
        var timeProvider = new FixedTimeProvider(now);
        var settingsService = new SettingsService(_database);
        return new DailyService(
            _database,
            new BudgetService(_database, settingsService, timeProvider),
            TestServices.CreateExpenseService(_database, timeProvider),
            settingsService,
            new UserClock(timeProvider, settingsService));
    }

    private Task<DailySummary> GetAsync(DateOnly today) => ServiceOn(today).GetAsync(CancellationToken.None);

    private async Task SaveAsync(QuickAddInput input) =>
        Assert.Empty(await ServiceOn(April10).SaveAsync(input, CancellationToken.None));

    private async Task SaveSettingsAsync(AppSettings settings) =>
        Assert.Empty(await new SettingsService(_database).SaveAsync(settings, CancellationToken.None));

    private async Task<Expense> SingleExpenseAsync()
    {
        await using var context = _database.CreateDbContext();
        return await context.Expenses.AsNoTracking().SingleAsync();
    }

    private async Task AddAsync(params Expense[] expenses)
    {
        await using var context = _database.CreateDbContext();
        context.Expenses.AddRange(expenses);
        await context.SaveChangesAsync();
    }

    private async Task AddBudgetAsync(Category category, Money amount)
    {
        await using var context = _database.CreateDbContext();
        context.MonthlyBudgets.Add(new MonthlyBudget { CategoryId = category.Id, Month = April, Amount = amount });
        await context.SaveChangesAsync();
    }
}
