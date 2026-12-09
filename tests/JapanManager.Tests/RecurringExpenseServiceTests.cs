using System.Globalization;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Features.Tasks;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace JapanManager.Tests;

public sealed class RecurringExpenseServiceTests : IDisposable
{
    private static readonly DateOnly April = new(2027, 4, 1);
    private static readonly DateOnly May = new(2027, 5, 1);

    private readonly BeforeNextExpenseInsert _beforeNextInsert = new();
    private readonly TestDatabase _database;
    private readonly Category _housing = new() { Name = "Housing", SortOrder = 1 };
    private readonly RecurringExpenseService _service;
    private readonly ExpenseService _expenses;

    public RecurringExpenseServiceTests()
    {
        _database = new TestDatabase(_beforeNextInsert);
        _service = ServiceOn(new DateOnly(2027, 4, 10));
        _expenses = TestServices.CreateExpenseService(_database, ClockOn(new DateOnly(2027, 4, 10)));

        using var context = _database.CreateDbContext();
        context.Categories.Add(_housing);
        context.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    [Theory]
    [InlineData(29, "2027-02-01", "2027-02-28")]
    [InlineData(30, "2027-02-01", "2027-02-28")]
    [InlineData(31, "2027-02-01", "2027-02-28")]
    [InlineData(29, "2028-02-01", "2028-02-29")]
    [InlineData(30, "2028-02-01", "2028-02-29")]
    [InlineData(31, "2028-02-01", "2028-02-29")]
    [InlineData(29, "2027-04-01", "2027-04-29")]
    [InlineData(30, "2027-04-01", "2027-04-30")]
    [InlineData(31, "2027-04-01", "2027-04-30")]
    [InlineData(31, "2027-05-01", "2027-05-31")]
    [InlineData(1, "2027-05-01", "2027-05-01")]
    public void GetDateInMonth_DayOfMonth_UsesLastDayWhenMissing(int day, string month, string expected)
    {
        Assert.Equal(Date(expected), RecurringExpenseService.GetDateInMonth(Rule(day), Date(month)));
    }

    [Theory]
    [InlineData("2027-04-15", null, true)]
    [InlineData("2027-04-16", null, false)]
    [InlineData("2027-01-01", "2027-04-15", true)]
    [InlineData("2027-01-01", "2027-04-14", false)]
    [InlineData("2027-04-15", "2027-04-15", true)]
    public void GetDateInMonth_StartAndEnd_AreInclusive(string start, string? end, bool inRange)
    {
        var rule = Rule(15, start, end);

        Assert.Equal(inRange ? new DateOnly(2027, 4, 15) : null, RecurringExpenseService.GetDateInMonth(rule, April));
    }

    [Theory]
    [InlineData("2027-01-01", null, "2027-04-15", "2027-04-15")]
    [InlineData("2027-01-01", null, "2027-04-16", "2027-05-15")]
    [InlineData("2027-01-01", null, "2027-12-16", "2028-01-15")]
    [InlineData("2027-08-16", null, "2027-04-01", "2027-09-15")]
    [InlineData("2027-01-01", "2027-05-14", "2027-04-16", null)]
    public void GetNextDate_ActiveRule_IsFirstScheduledDateFromToday(
        string start,
        string? end,
        string today,
        string? expected)
    {
        Assert.Equal(
            expected is null ? null : Date(expected),
            RecurringExpenseService.GetNextDate(Rule(15, start, end), Date(today)));
    }

    [Fact]
    public void GetNextDate_PausedRule_IsNull()
    {
        var rule = Rule(15);
        rule.Active = false;

        Assert.Null(RecurringExpenseService.GetNextDate(rule, April));
    }

    [Fact]
    public async Task GenerateAsync_NewRule_CreatesPlannedEntriesForCurrentAndNextMonth()
    {
        var rule = await AddRuleAsync(Input(day: 27));

        await GenerateAsync();

        var entries = await EntriesAsync();
        Assert.Equal([new DateOnly(2027, 4, 27), new DateOnly(2027, 5, 27)], entries.Select(entry => entry.Date));
        Assert.Equal([April, May], entries.Select(entry => entry.RecurringMonth));
        Assert.All(entries, entry =>
        {
            Assert.Equal(rule.Id, entry.RecurringRuleId);
            Assert.Equal("Rent", entry.Description);
            Assert.Equal(new Money(60_000m, Currency.JPY), entry.Planned);
            Assert.Null(entry.Actual);
            Assert.Null(entry.RateEurJpy);
            Assert.Equal(_housing.Id, entry.CategoryId);
            Assert.Equal(ExpenseBucket.Living, entry.Bucket);
            Assert.Equal(ExpenseStatus.Planned, entry.Status);
            Assert.Equal(PaymentMethod.BankTransfer, entry.PaymentMethod);
        });
    }

    [Fact]
    public async Task GenerateAsync_Twice_CreatesNoDuplicates()
    {
        await AddRuleAsync(Input());

        await GenerateAsync();
        await GenerateAsync();

        Assert.Equal(2, (await EntriesAsync()).Count);
    }

    [Fact]
    public async Task GenerateAsync_AnotherTabGeneratesFirst_LeavesOneEntryPerRuleAndMonth()
    {
        var rent = await AddRuleAsync(Input());
        var mobile = await AddRuleAsync(Input());
        _beforeNextInsert.Action = GenerateAsync;

        await GenerateAsync();

        Assert.Null(_beforeNextInsert.Action);
        var entries = await EntriesAsync();
        Assert.Equal(4, entries.Count);
        Assert.Equal(
            new HashSet<(Guid?, DateOnly?)> { (rent.Id, April), (rent.Id, May), (mobile.Id, April), (mobile.Id, May) },
            entries.Select(entry => (entry.RecurringRuleId, entry.RecurringMonth)).ToHashSet());
    }

    [Fact]
    public async Task GenerateAsync_AnotherTabDeletesRule_CreatesNothingForIt()
    {
        var rule = await AddRuleAsync(Input());
        _beforeNextInsert.Action = () => _service.DeleteAsync(rule.Id, CancellationToken.None);

        await GenerateAsync();

        Assert.Null(_beforeNextInsert.Action);
        Assert.Empty(await EntriesAsync());
    }

    [Fact]
    public async Task GenerateAsync_InDecember_IncludesJanuary()
    {
        await AddRuleAsync(Input(day: 31));

        await ServiceOn(new DateOnly(2027, 12, 31)).GenerateAsync(CancellationToken.None);

        Assert.Equal(
            [new DateOnly(2027, 12, 31), new DateOnly(2028, 1, 31)],
            (await EntriesAsync()).Select(entry => entry.Date));
    }

    [Fact]
    public async Task GenerateAsync_AroundMidnight_UsesMonthInUserTimeZone()
    {
        var settingsService = new SettingsService(_database);
        var settings = await settingsService.GetAsync(CancellationToken.None);
        settings.TimeZoneId = "Asia/Tokyo";
        await settingsService.SaveAsync(settings, CancellationToken.None);
        await AddRuleAsync(Input());

        // 30 April in UTC, and already 1 May in Tokyo.
        await ServiceAt(new DateTimeOffset(2027, 4, 30, 16, 0, 0, TimeSpan.Zero)).GenerateAsync(CancellationToken.None);

        Assert.Equal([May, new DateOnly(2027, 6, 1)], (await EntriesAsync()).Select(entry => entry.RecurringMonth));
    }

    [Fact]
    public async Task GenerateAsync_MonthsWithoutOpeningTheApp_AreNotBackfilled()
    {
        await AddRuleAsync(Input());
        await GenerateAsync();

        await ServiceOn(new DateOnly(2027, 8, 5)).GenerateAsync(CancellationToken.None);

        Assert.Equal([4, 5, 8, 9], (await EntriesAsync()).Select(entry => entry.Date.Month));
    }

    [Fact]
    public async Task GenerateAsync_PausedRule_CreatesNothingUntilResumed()
    {
        var rule = await AddRuleAsync(Input());
        await _service.SetActiveAsync(rule.Id, false, CancellationToken.None);
        await GenerateAsync();
        Assert.Empty(await EntriesAsync());

        await _service.SetActiveAsync(rule.Id, true, CancellationToken.None);
        await GenerateAsync();

        Assert.Equal(2, (await EntriesAsync()).Count);
    }

    [Fact]
    public async Task GenerateAsync_EntryMovedToAnotherMonth_IsNotGeneratedAgain()
    {
        await AddRuleAsync(Input());
        await GenerateAsync();
        var may = (await EntriesAsync())[1];
        var input = Assert.IsType<ExpenseInput>(await _expenses.FindAsync(may.Id, CancellationToken.None));
        input.Date = new DateOnly(2027, 4, 30);
        Assert.Empty(await _expenses.SaveAsync(input, CancellationToken.None));

        await GenerateAsync();

        var entries = await EntriesAsync();
        Assert.Equal([April, new DateOnly(2027, 4, 30)], entries.Select(entry => entry.Date));
        Assert.Equal([April, May], entries.Select(entry => entry.RecurringMonth));
    }

    [Fact]
    public async Task GenerateAsync_PaidEntry_IsNotGeneratedAgain()
    {
        await AddRuleAsync(Input());
        await GenerateAsync();
        await PayAsync((await EntriesAsync())[1].Id);

        await GenerateAsync();

        Assert.Equal(
            [ExpenseStatus.Planned, ExpenseStatus.Paid],
            (await EntriesAsync()).Select(entry => entry.Status));
    }

    [Fact]
    public async Task DeleteExpense_PlannedEntry_IsSkippedAndNotGeneratedAgain()
    {
        await AddRuleAsync(Input());
        await GenerateAsync();
        var april = (await EntriesAsync())[0];

        await _expenses.DeleteAsync(april.Id, CancellationToken.None);
        await GenerateAsync();

        Assert.Equal(
            [ExpenseStatus.Skipped, ExpenseStatus.Planned],
            (await EntriesAsync()).Select(entry => entry.Status));
    }

    [Fact]
    public async Task DeleteExpense_SkippedEntry_StaysSkippedWhileItsRuleExists()
    {
        var rule = await AddRuleAsync(Input());
        await GenerateAsync();
        var april = (await EntriesAsync())[0];
        await _expenses.DeleteAsync(april.Id, CancellationToken.None);

        await _expenses.DeleteAsync(april.Id, CancellationToken.None);
        Assert.Equal(ExpenseStatus.Skipped, (await EntriesAsync())[0].Status);

        await _service.DeleteAsync(rule.Id, CancellationToken.None);
        await _expenses.DeleteAsync(april.Id, CancellationToken.None);
        Assert.Equal([May], (await EntriesAsync()).Select(entry => entry.RecurringMonth));
    }

    [Fact]
    public async Task DeleteExpense_PaidEntry_IsDeletedAndGeneratedAgain()
    {
        await AddRuleAsync(Input());
        await GenerateAsync();
        var april = (await EntriesAsync())[0];
        await PayAsync(april.Id);

        await _expenses.DeleteAsync(april.Id, CancellationToken.None);
        Assert.Equal([May], (await EntriesAsync()).Select(entry => entry.RecurringMonth));

        await GenerateAsync();
        var entries = await EntriesAsync();
        Assert.Equal([April, May], entries.Select(entry => entry.RecurringMonth));
        Assert.All(entries, entry => Assert.Equal(ExpenseStatus.Planned, entry.Status));
    }

    [Fact]
    public async Task DeleteExpense_PlannedEntryLinkedToTask_ClearsTheLink()
    {
        await AddRuleAsync(Input());
        await GenerateAsync();
        var april = (await EntriesAsync())[0];
        var section = new TaskSection { Name = "Housing", SortOrder = 1 };
        var task = new RelocationTask { Title = "Pay rent", SectionId = section.Id, PlannedExpenseId = april.Id };
        await using (var context = _database.CreateDbContext())
        {
            context.TaskSections.Add(section);
            context.Tasks.Add(task);
            await context.SaveChangesAsync();
        }

        await _expenses.DeleteAsync(april.Id, CancellationToken.None);

        await using var check = _database.CreateDbContext();
        Assert.Null((await check.Tasks.SingleAsync()).PlannedExpenseId);

        // Another tab may still offer the skipped entry.
        var clock = ClockOn(new DateOnly(2027, 4, 10));
        var tasks = new TaskService(_database, _expenses, new UserClock(clock, new SettingsService(_database)), clock);
        Assert.Equal(
            nameof(RelocationTask.PlannedExpenseId),
            Assert.Single(await tasks.ValidateAsync(task, CancellationToken.None)).Field);
    }

    [Fact]
    public async Task RestoreExpense_SkippedEntry_IsPlannedAgain()
    {
        await AddRuleAsync(Input());
        await GenerateAsync();
        var april = (await EntriesAsync())[0];
        await _expenses.DeleteAsync(april.Id, CancellationToken.None);

        await _expenses.RestoreAsync(april.Id, CancellationToken.None);

        var restored = (await EntriesAsync())[0];
        Assert.Equal((april.Id, ExpenseStatus.Planned), (restored.Id, restored.Status));
        Assert.Equal(april.Planned, restored.Planned);
    }

    [Fact]
    public async Task RestoreExpense_PaidEntry_StaysPaid()
    {
        await AddRuleAsync(Input());
        await GenerateAsync();
        var april = (await EntriesAsync())[0];
        await PayAsync(april.Id);

        await _expenses.RestoreAsync(april.Id, CancellationToken.None);

        Assert.Contains(await EntriesAsync(), entry => entry.Id == april.Id && entry.Status == ExpenseStatus.Paid);
    }

    [Fact]
    public async Task GetExpenseList_SkippedEntry_AppearsOnlyInItsOwnFilterAndNeverInTotals()
    {
        await AddRuleAsync(Input());
        await GenerateAsync();
        var april = (await EntriesAsync())[0];
        await _expenses.DeleteAsync(april.Id, CancellationToken.None);

        var all = await _expenses.GetListAsync(new ExpenseFilter(), CancellationToken.None);
        var skipped = await _expenses.GetListAsync(
            new ExpenseFilter(Status: ExpenseStatus.Skipped),
            CancellationToken.None);

        Assert.Equal(May, Assert.Single(all.Items).Expense.RecurringMonth);
        Assert.Equal(new Money(60_000m, Currency.JPY), all.PlannedTotal(Currency.JPY));
        var item = Assert.Single(skipped.Items);
        Assert.Equal((april.Id, false), (item.Expense.Id, item.IsOverdue));
        Assert.Equal(new Money(0m, Currency.JPY), skipped.PlannedTotal(Currency.JPY));
        Assert.Equal(new Money(0m, Currency.JPY), skipped.PaidTotal(Currency.JPY));
    }

    [Fact]
    public async Task SaveAsync_EditedRule_ChangesOnlyEntriesNotYetGenerated()
    {
        var rule = await AddRuleAsync(Input());
        await GenerateAsync();
        var input = Assert.IsType<RecurringRuleInput>(await _service.FindAsync(rule.Id, CancellationToken.None));
        input.Amount = 65_000m;
        input.DayOfMonth = 20;
        Assert.Empty(await _service.SaveAsync(input, CancellationToken.None));

        await ServiceOn(new DateOnly(2027, 5, 10)).GenerateAsync(CancellationToken.None);

        Assert.Equal(
            [(April, 60_000m), (May, 60_000m), (new DateOnly(2027, 6, 20), 65_000m)],
            (await EntriesAsync()).Select(entry => (entry.Date, entry.Amount.Amount)));
    }

    [Fact]
    public async Task SaveAsync_EditedPausedRule_StaysPaused()
    {
        var rule = await AddRuleAsync(Input());
        await _service.SetActiveAsync(rule.Id, false, CancellationToken.None);
        var input = Assert.IsType<RecurringRuleInput>(await _service.FindAsync(rule.Id, CancellationToken.None));

        Assert.Empty(await _service.SaveAsync(input, CancellationToken.None));

        Assert.False(Assert.Single(await _service.GetListAsync(CancellationToken.None)).Rule.Active);
    }

    [Fact]
    public async Task SetActiveAsync_Paused_LeavesExistingEntriesAlone()
    {
        var rule = await AddRuleAsync(Input());
        await GenerateAsync();

        await _service.SetActiveAsync(rule.Id, false, CancellationToken.None);
        await GenerateAsync();

        Assert.All(await EntriesAsync(), entry => Assert.Equal(ExpenseStatus.Planned, entry.Status));
        Assert.Equal(2, (await EntriesAsync()).Count);
    }

    [Fact]
    public async Task DeleteAsync_RulesWithEntries_KeepsEntriesAndClearsTheirLink()
    {
        var rent = await AddRuleAsync(Input());
        var mobile = await AddRuleAsync(Input());
        await GenerateAsync();

        await _service.DeleteAsync(rent.Id, CancellationToken.None);
        await _service.DeleteAsync(mobile.Id, CancellationToken.None);
        await GenerateAsync();

        var entries = await EntriesAsync();
        Assert.Equal(4, entries.Count);
        Assert.All(entries, entry => Assert.Null(entry.RecurringRuleId));
    }

    [Fact]
    public async Task SaveAsync_InvalidInput_ReportsEachFieldAndSavesNothing()
    {
        var input = Input(day: 32);
        input.Description = " ";
        input.Amount = 10.5m;
        input.CategoryId = Guid.Empty;
        input.EndDate = input.StartDate.AddDays(-1);

        var errors = await _service.SaveAsync(input, CancellationToken.None);

        Assert.Equal(
            [
                nameof(RecurringRuleInput.Description),
                nameof(RecurringRuleInput.Amount),
                nameof(RecurringRuleInput.DayOfMonth),
                nameof(RecurringRuleInput.EndDate),
                nameof(RecurringRuleInput.CategoryId),
            ],
            errors.Select(error => error.Field));
        Assert.Empty(await _service.GetListAsync(CancellationToken.None));
    }

    private static DateOnly Date(string date) => DateOnly.Parse(date, CultureInfo.InvariantCulture);

    private static RecurringRule Rule(int day, string start = "2027-01-01", string? end = null) =>
        new()
        {
            Amount = new Money(60_000m, Currency.JPY),
            DayOfMonth = day,
            StartDate = Date(start),
            EndDate = end is null ? null : Date(end),
        };

    private static FixedTimeProvider ClockOn(DateOnly date) =>
        new(new DateTimeOffset(date, new TimeOnly(12, 0), TimeSpan.Zero));

    private RecurringExpenseService ServiceOn(DateOnly date) => ServiceAt(ClockOn(date).GetUtcNow());

    private RecurringExpenseService ServiceAt(DateTimeOffset now)
    {
        var timeProvider = new FixedTimeProvider(now);
        return new RecurringExpenseService(
            _database,
            new UserClock(timeProvider, new SettingsService(_database)),
            timeProvider);
    }

    private RecurringRuleInput Input(int day = 1) =>
        new()
        {
            Description = "Rent",
            Currency = Currency.JPY,
            Amount = 60_000m,
            CategoryId = _housing.Id,
            PaymentMethod = PaymentMethod.BankTransfer,
            DayOfMonth = day,
            StartDate = new DateOnly(2027, 4, 1),
        };

    private async Task<RecurringRule> AddRuleAsync(RecurringRuleInput input)
    {
        Assert.Empty(await _service.SaveAsync(input, CancellationToken.None));
        await using var context = _database.CreateDbContext();
        return await context.RecurringRules.AsNoTracking().SingleAsync(rule => rule.Id == input.Id);
    }

    private Task GenerateAsync() => _service.GenerateAsync(CancellationToken.None);

    private async Task PayAsync(Guid expenseId)
    {
        var payment = Assert.IsType<ExpensePayment>(
            await _expenses.StartPaymentAsync(expenseId, CancellationToken.None));
        Assert.Empty(await _expenses.MarkPaidAsync(payment, CancellationToken.None));
    }

    private async Task<List<Expense>> EntriesAsync()
    {
        await using var context = _database.CreateDbContext();
        return await context.Expenses.AsNoTracking()
            .OrderBy(expense => expense.RecurringMonth)
            .ToListAsync();
    }

    // Runs once, between generation reading the existing entries and inserting its first one.
    private sealed class BeforeNextExpenseInsert : SaveChangesInterceptor
    {
        public Func<Task>? Action { get; set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (Action is { } action && eventData.Context?.ChangeTracker.Entries<Expense>().Any() == true)
            {
                Action = null;
                await action();
            }

            return result;
        }
    }
}
