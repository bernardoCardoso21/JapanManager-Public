using System.Globalization;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Tests;

public sealed class ExpenseServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 8);

    private readonly TestDatabase _database = new();
    private readonly Category _school = new() { Name = "School", SortOrder = 1 };
    private readonly Category _travel = new() { Name = "Travel", SortOrder = 2 };
    private readonly ExpenseService _service;

    public ExpenseServiceTests()
    {
        _service = TestServices.CreateExpenseService(_database, new FixedTimeProvider(Now));

        using var context = _database.CreateDbContext();
        context.Categories.AddRange(_school, _travel);
        context.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    [Theory]
    [InlineData(ExpenseStatus.Planned, 100, null)]
    [InlineData(ExpenseStatus.Paid, null, 100)]
    [InlineData(ExpenseStatus.Paid, 100, 120)]
    public void Validate_ValidStatusAndAmounts_HasNoErrors(ExpenseStatus status, int? planned, int? actual)
    {
        Assert.Empty(ExpenseService.Validate(Input(status, planned, actual), Today));
    }

    [Theory]
    [InlineData(ExpenseStatus.Planned, null, null, nameof(ExpenseInput.PlannedAmount))]
    [InlineData(ExpenseStatus.Planned, 100, 100, nameof(ExpenseInput.ActualAmount))]
    [InlineData(ExpenseStatus.Planned, 0, null, nameof(ExpenseInput.PlannedAmount))]
    [InlineData(ExpenseStatus.Planned, -5, null, nameof(ExpenseInput.PlannedAmount))]
    [InlineData(ExpenseStatus.Paid, 100, null, nameof(ExpenseInput.ActualAmount))]
    [InlineData(ExpenseStatus.Paid, null, 0, nameof(ExpenseInput.ActualAmount))]
    [InlineData(ExpenseStatus.Paid, -5, 100, nameof(ExpenseInput.PlannedAmount))]
    public void Validate_InvalidStatusAndAmounts_ReportsField(
        ExpenseStatus status,
        int? planned,
        int? actual,
        string field)
    {
        Assert.Equal(field, Assert.Single(ExpenseService.Validate(Input(status, planned, actual), Today)).Field);
    }

    [Theory]
    [InlineData("10.5", Currency.JPY, false)]
    [InlineData("10", Currency.JPY, true)]
    [InlineData("1.234", Currency.EUR, false)]
    [InlineData("1.23", Currency.EUR, true)]
    [InlineData("79228162514264337593543950335", Currency.EUR, false)]
    public void Validate_AmountPrecisionAndSize_FollowsCurrency(string amount, Currency currency, bool valid)
    {
        var input = Input(ExpenseStatus.Planned, null, null);
        input.PlannedAmount = decimal.Parse(amount, CultureInfo.InvariantCulture);
        input.Currency = currency;

        Assert.Equal(valid, ExpenseService.Validate(input, Today).Count == 0);
    }

    [Fact]
    public void Validate_PaidWithoutMethod_IsRejected()
    {
        var input = Input(ExpenseStatus.Paid, null, 100);
        input.PaymentMethod = null;

        Assert.Equal(
            nameof(ExpenseInput.PaymentMethod),
            Assert.Single(ExpenseService.Validate(input, Today)).Field);
    }

    [Theory]
    [InlineData(ExpenseStatus.Paid, 0, true)]
    [InlineData(ExpenseStatus.Paid, 1, false)]
    [InlineData(ExpenseStatus.Planned, 1, true)]
    public void Validate_DateAroundToday_RejectsOnlyFuturePayments(ExpenseStatus status, int days, bool valid)
    {
        var input = status == ExpenseStatus.Paid ? Input(status, null, 100) : Input(status, 100, null);
        input.Date = Today.AddDays(days);

        Assert.Equal(valid, ExpenseService.Validate(input, Today).Count == 0);
    }

    [Fact]
    public void Validate_Skipped_IsRejected()
    {
        Assert.Equal(
            nameof(ExpenseInput.Status),
            Assert.Single(ExpenseService.Validate(Input(ExpenseStatus.Skipped, 100, null), Today)).Field);
    }

    [Fact]
    public async Task SaveAsync_MissingDescriptionAndCategory_IsRejected()
    {
        var input = Input(ExpenseStatus.Planned, 100, null);
        input.Description = " ";
        input.CategoryId = Guid.Empty;

        var errors = await _service.SaveAsync(input, CancellationToken.None);

        Assert.Equal(
            [nameof(ExpenseInput.Description), nameof(ExpenseInput.CategoryId)],
            errors.Select(error => error.Field));
        Assert.Empty((await ListAsync()).Items);
    }

    [Theory]
    [InlineData(100, 120, 20)]
    [InlineData(100, 90, -10)]
    [InlineData(100, 100, 0)]
    [InlineData(null, 100, null)]
    public async Task Variance_PaidExpense_IsActualMinusPlanned(int? planned, int actual, int? expected)
    {
        var expense = await AddAsync(Input(ExpenseStatus.Paid, planned, actual));

        Assert.Equal(expected, (int?)expense.Variance?.Amount);
    }

    [Fact]
    public async Task SaveAsync_Planned_StoresNoRate()
    {
        await StoreRateAsync(Today, 174m);

        Assert.Null((await AddAsync(Input(ExpenseStatus.Planned, 100, null))).RateEurJpy);
    }

    [Fact]
    public async Task SaveAsync_PaidThenNewerRateStored_KeepsSnapshot()
    {
        await StoreRateAsync(Today, 174m);
        var expense = await AddAsync(Input(ExpenseStatus.Paid, null, 100));
        Assert.Equal(174m, expense.RateEurJpy);

        await StoreRateAsync(Today, 190m);
        var input = await FindInputAsync(expense.Id);
        input.ActualAmount = 150m;
        input.Description = "Edited";

        var edited = await AddAsync(input);
        Assert.Equal(174m, edited.RateEurJpy);
        Assert.Equal("Edited", edited.Description);
        Assert.Equal(new Money(150m, Currency.EUR), edited.Actual);
    }

    [Fact]
    public async Task SaveAsync_PaidDateChanged_TakesNewSnapshot()
    {
        await StoreRateAsync(Today.AddDays(-1), 170m);
        await StoreRateAsync(Today, 174m);
        var expense = await AddAsync(Input(ExpenseStatus.Paid, null, 100));

        var input = await FindInputAsync(expense.Id);
        input.Date = Today.AddDays(-1);

        Assert.Equal(170m, (await AddAsync(input)).RateEurJpy);
    }

    [Fact]
    public async Task SaveAsync_BackdatedWithoutStoredRate_FetchesIt()
    {
        var september = new DateOnly(2026, 9, 1);
        var service = TestServices.CreateExpenseService(
            _database,
            new FixedTimeProvider(Now),
            StubHttpMessageHandler.Returning(TestServices.RateBody(september, "171.5")));
        var input = Input(ExpenseStatus.Paid, null, 100);
        input.Date = september;

        Assert.Empty(await service.SaveAsync(input, CancellationToken.None));

        Assert.Equal(171.5m, (await StoredAsync(input.Id)).RateEurJpy);
    }

    [Fact]
    public async Task SaveAsync_BackdatedAndFetchFails_SavesWithPlanningRate()
    {
        var input = Input(ExpenseStatus.Paid, null, 100);
        input.Date = new DateOnly(2026, 9, 1);

        Assert.Equal(185m, (await AddAsync(input)).RateEurJpy);
    }

    [Fact]
    public async Task SaveAsync_PaidBackToPlanned_ClearsActualAndRate()
    {
        var expense = await AddAsync(Input(ExpenseStatus.Paid, 100, 120));
        var input = await FindInputAsync(expense.Id);
        input.Status = ExpenseStatus.Planned;
        input.ActualAmount = null;

        var planned = await AddAsync(input);

        Assert.Null(planned.Actual);
        Assert.Null(planned.RateEurJpy);
        Assert.Equal(new Money(100m, Currency.EUR), planned.Planned);
    }

    [Fact]
    public async Task StartPaymentAsync_PlannedExpense_PrefillsPlannedAmountAndToday()
    {
        var input = Input(ExpenseStatus.Planned, 100, null);
        input.Date = Today.AddDays(30);
        await AddAsync(input);

        var payment = await _service.StartPaymentAsync(input.Id, CancellationToken.None);

        Assert.Equal((100m, Today), (payment?.Amount, payment?.Date));
    }

    [Fact]
    public async Task StartPaymentAsync_PaidOrMissingExpense_ReturnsNull()
    {
        var paid = await AddAsync(Input(ExpenseStatus.Paid, 100, 100));

        Assert.Null(await _service.StartPaymentAsync(paid.Id, CancellationToken.None));
        Assert.Null(await _service.StartPaymentAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task MarkPaidAsync_PlannedExpense_SetsActualDateMethodAndSnapshot()
    {
        await StoreRateAsync(Today, 174m);
        var input = Input(ExpenseStatus.Planned, 100, null);
        input.Date = Today.AddDays(30);
        await AddAsync(input);
        var payment = await StartPaymentAsync(input.Id);
        payment.Amount = 120m;
        payment.Method = PaymentMethod.CardRevolut;

        Assert.Empty(await _service.MarkPaidAsync(payment, CancellationToken.None));

        var paid = await StoredAsync(input.Id);
        Assert.Equal(ExpenseStatus.Paid, paid.Status);
        Assert.Equal(new Money(100m, Currency.EUR), paid.Planned);
        Assert.Equal(new Money(120m, Currency.EUR), paid.Actual);
        Assert.Equal(Today, paid.Date);
        Assert.Equal(PaymentMethod.CardRevolut, paid.PaymentMethod);
        Assert.Equal(174m, paid.RateEurJpy);
    }

    [Fact]
    public async Task MarkPaidAsync_InvalidPayment_ReportsEachFieldAndChangesNothing()
    {
        var expense = await AddAsync(Input(ExpenseStatus.Planned, 100, null));
        var payment = await StartPaymentAsync(expense.Id);
        payment.Amount = 0m;
        payment.Date = Today.AddDays(1);
        payment.Method = null;

        var errors = await _service.MarkPaidAsync(payment, CancellationToken.None);

        Assert.Equal(
            [nameof(ExpensePayment.Amount), nameof(ExpensePayment.Date), nameof(ExpensePayment.Method)],
            errors.Select(error => error.Field).Order());
        Assert.Equal(ExpenseStatus.Planned, (await StoredAsync(expense.Id)).Status);
    }

    [Fact]
    public async Task MarkPaidAsync_AlreadyPaid_KeepsFirstPayment()
    {
        var expense = await AddAsync(Input(ExpenseStatus.Planned, 100, null));
        var first = await StartPaymentAsync(expense.Id);
        var second = await StartPaymentAsync(expense.Id);
        second.Amount = 999m;
        Assert.Empty(await _service.MarkPaidAsync(first, CancellationToken.None));

        Assert.Single(await _service.MarkPaidAsync(second, CancellationToken.None));

        Assert.Equal(new Money(100m, Currency.EUR), (await StoredAsync(expense.Id)).Actual);
    }

    [Fact]
    public async Task GetListAsync_MixedCurrencies_KeepsPlannedAndPaidTotalsSeparate()
    {
        await StoreRateAsync(Today, 170m);
        await AddAsync(Input(ExpenseStatus.Planned, 900, null));
        await AddAsync(Input(ExpenseStatus.Planned, 577_500, null, Currency.JPY));
        await AddAsync(Input(ExpenseStatus.Paid, 50, 65));
        await AddAsync(Input(ExpenseStatus.Paid, null, 17_000, Currency.JPY));

        var list = await ListAsync();

        Assert.Equal(new Money(4_021.62m, Currency.EUR), list.PlannedTotal(Currency.EUR));
        Assert.Equal(new Money(744_000m, Currency.JPY), list.PlannedTotal(Currency.JPY));
        Assert.Equal(new Money(165m, Currency.EUR), list.PaidTotal(Currency.EUR));
        Assert.Equal(new Money(28_050m, Currency.JPY), list.PaidTotal(Currency.JPY));
    }

    [Fact]
    public async Task GetListAsync_PlanningRateChanged_ChangesOnlyPlannedTotal()
    {
        await AddAsync(Input(ExpenseStatus.Planned, 100, null));
        await AddAsync(Input(ExpenseStatus.Paid, null, 100));
        var settingsService = new SettingsService(_database);
        var settings = await settingsService.GetAsync(CancellationToken.None);
        settings.PlanningRateEurJpy = 200m;
        await settingsService.SaveAsync(settings, CancellationToken.None);

        var list = await ListAsync();

        Assert.Equal(new Money(20_000m, Currency.JPY), list.PlannedTotal(Currency.JPY));
        Assert.Equal(new Money(18_500m, Currency.JPY), list.PaidTotal(Currency.JPY));
    }

    [Fact]
    public async Task GetListAsync_Filters_LimitItemsAndTotals()
    {
        var early = Input(ExpenseStatus.Planned, 1, null);
        early.Date = Today.AddDays(1);
        var late = Input(ExpenseStatus.Planned, 2, null);
        late.Date = Today.AddDays(5);
        var living = Input(ExpenseStatus.Planned, 4, null);
        living.Date = Today.AddDays(3);
        living.Bucket = ExpenseBucket.Living;
        living.CategoryId = _travel.Id;
        foreach (var input in new[] { early, late, living, Input(ExpenseStatus.Paid, null, 8) })
        {
            await AddAsync(input);
        }

        async Task<(decimal Planned, decimal Paid)> TotalsAsync(ExpenseFilter filter)
        {
            var list = await _service.GetListAsync(filter, CancellationToken.None);
            return (list.PlannedTotal(Currency.EUR).Amount, list.PaidTotal(Currency.EUR).Amount);
        }

        Assert.Equal((7m, 8m), await TotalsAsync(new ExpenseFilter()));
        Assert.Equal((5m, 0m), await TotalsAsync(new ExpenseFilter(From: early.Date, To: living.Date)));
        Assert.Equal((4m, 0m), await TotalsAsync(new ExpenseFilter(Bucket: ExpenseBucket.Living)));
        Assert.Equal((0m, 8m), await TotalsAsync(new ExpenseFilter(Status: ExpenseStatus.Paid)));
        Assert.Equal((3m, 8m), await TotalsAsync(new ExpenseFilter(CategoryId: _school.Id)));
    }

    [Fact]
    public async Task GetListAsync_SeveralDates_OrdersNewestFirstAndMarksOnlyPastPlannedOverdue()
    {
        foreach (var days in new[] { -1, 0, 1 })
        {
            var input = Input(ExpenseStatus.Planned, 100, null);
            input.Date = Today.AddDays(days);
            await AddAsync(input);
        }

        var paid = Input(ExpenseStatus.Paid, null, 100);
        paid.Date = Today.AddDays(-2);
        await AddAsync(paid);

        Assert.Equal(
            [(1, false), (0, false), (-1, true), (-2, false)],
            (await ListAsync()).Items.Select(
                item => (item.Expense.Date.DayNumber - Today.DayNumber, item.IsOverdue)));
    }

    [Fact]
    public async Task GetLinkableAsync_PaidExpenses_AreLeftOutUnlessLinked()
    {
        var planned = await AddAsync(Input(ExpenseStatus.Planned, 100, null));
        var paid = await AddAsync(Input(ExpenseStatus.Paid, null, 100));

        Assert.Equal(
            [planned.Id],
            (await _service.GetLinkableAsync(null, CancellationToken.None)).Select(expense => expense.Id));
        Assert.Equal(2, (await _service.GetLinkableAsync(paid.Id, CancellationToken.None)).Count);
    }

    private ExpenseInput Input(
        ExpenseStatus status,
        int? planned,
        int? actual,
        Currency currency = Currency.EUR) =>
        new()
        {
            Date = Today,
            Description = "Expense",
            CategoryId = _school.Id,
            Status = status,
            Currency = currency,
            PlannedAmount = planned,
            ActualAmount = actual,
            PaymentMethod = PaymentMethod.Cash,
        };

    private async Task<Expense> AddAsync(ExpenseInput input)
    {
        Assert.Empty(await _service.SaveAsync(input, CancellationToken.None));
        return await StoredAsync(input.Id);
    }

    private async Task<Expense> StoredAsync(Guid id)
    {
        await using var context = _database.CreateDbContext();
        return await context.Expenses.AsNoTracking().SingleAsync(expense => expense.Id == id);
    }

    private async Task<ExpenseInput> FindInputAsync(Guid id) =>
        Assert.IsType<ExpenseInput>(await _service.FindAsync(id, CancellationToken.None));

    private async Task<ExpensePayment> StartPaymentAsync(Guid id) =>
        Assert.IsType<ExpensePayment>(await _service.StartPaymentAsync(id, CancellationToken.None));

    private Task<ExpenseList> ListAsync() => _service.GetListAsync(new ExpenseFilter(), CancellationToken.None);

    private async Task StoreRateAsync(DateOnly date, decimal eurJpy)
    {
        await using var context = _database.CreateDbContext();
        await context.ExchangeRates.Where(rate => rate.Date == date).ExecuteDeleteAsync();
        context.ExchangeRates.Add(new ExchangeRate { Date = date, EurJpy = eurJpy, FetchedAt = Now });
        await context.SaveChangesAsync();
    }
}
