using System.Globalization;
using JapanManager.Web.Features.Dashboard;
using JapanManager.Web.Features.Documents;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Features.Tasks;
using JapanManager.Web.Services;

namespace JapanManager.Tests;

public sealed class DashboardServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 8);
    private static readonly DateOnly Departure = new(2027, 3, 17);
    private static readonly DateOnly ClassStart = new(2027, 4, 5);

    private readonly TestDatabase _database = new();
    private readonly DashboardService _service;
    private readonly TaskSection _section = new() { Name = "Visa", SortOrder = 1 };
    private readonly Category _category = new() { Name = "Fees", SortOrder = 1 };

    public DashboardServiceTests()
    {
        var clock = new FixedTimeProvider(Now);
        var settingsService = new SettingsService(_database);
        var userClock = new UserClock(clock, settingsService);
        var expenseService = TestServices.CreateExpenseService(_database, clock);
        _service = new DashboardService(
            new TaskService(_database, expenseService, userClock, clock),
            expenseService,
            new DocumentService(_database, userClock),
            settingsService,
            userClock);

        using var context = _database.CreateDbContext();
        context.TaskSections.Add(_section);
        context.Categories.Add(_category);
        context.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    [Theory]
    [InlineData(-30, true, true)]
    [InlineData(-1, true, true)]
    [InlineData(0, true, false)]
    [InlineData(7, true, false)]
    [InlineData(8, false, false)]
    public async Task GetDeadlinesAsync_ItemAtBoundary_IsIncludedUpToSevenDaysAhead(
        int days,
        bool included,
        bool overdue)
    {
        await AddAsync(NewTask("Task", days));
        await AddAsync(Planned("Expense", days));

        var deadlines = await GetDeadlinesAsync();

        Assert.Equal(included ? 2 : 0, deadlines.Count);
        Assert.All(deadlines, deadline => Assert.Equal(overdue, deadline.IsOverdue));
    }

    [Fact]
    public async Task GetDeadlinesAsync_TasksAndExpenses_AreSortedByDateWithOverdueFirst()
    {
        await AddAsync(NewTask("Later task", 5), NewTask("Old task", -2), NewTask("Today task", 0));
        await AddAsync(Planned("Older expense", -3), Planned("Soon expense", 2), Planned("Today expense", 0));

        var deadlines = await GetDeadlinesAsync();

        Assert.Equal(
            ["Older expense", "Old task", "Today expense", "Today task", "Soon expense", "Later task"],
            deadlines.Select(deadline => deadline.Title));
    }

    [Fact]
    public async Task GetDeadlinesAsync_DonePaidAndSkipped_AreExcluded()
    {
        var done = NewTask("Done", -1);
        done.Status = RelocationTaskStatus.Done;
        await AddAsync(done, new RelocationTask { Title = "No date", SectionId = _section.Id });
        var paid = Planned("Paid", 0);
        paid.Status = ExpenseStatus.Paid;
        paid.Actual = paid.Planned;
        var skipped = Planned("Skipped", 0);
        skipped.Status = ExpenseStatus.Skipped;
        await AddAsync(paid, skipped);

        Assert.Empty(await GetDeadlinesAsync());
    }

    [Fact]
    public async Task GetDeadlinesAsync_TaskWithLinkedExpense_ShowsBoth()
    {
        var expense = Planned("Visa fee", 3);
        await AddAsync(expense);
        var task = NewTask("Apply for visa", 1);
        task.PlannedExpenseId = expense.Id;
        await AddAsync(task);

        var deadlines = await GetDeadlinesAsync();

        Assert.Equal(
            [("Apply for visa", null), ("Visa fee", new Money(3_000m, Currency.JPY))],
            deadlines.Select(deadline => (deadline.Title, deadline.Amount)));
    }

    [Theory]
    [InlineData(-40, true, true, false)]
    [InlineData(0, true, false, true)]
    [InlineData(7, true, false, true)]
    [InlineData(8, true, false, false)]
    [InlineData(90, true, false, false)]
    [InlineData(91, false, false, false)]
    public async Task GetDeadlinesAsync_DocumentAtBoundary_IsIncludedUpToNinetyDaysAhead(
        int days,
        bool included,
        bool overdue,
        bool urgent)
    {
        await AddAsync(Expiring("Passport", days));

        var deadlines = await GetDeadlinesAsync();

        Assert.Equal(
            included ? [new Deadline("Passport", Today.AddDays(days), overdue, DeadlineKind.Document, null, urgent)] : [],
            deadlines);
    }

    [Fact]
    public async Task GetDeadlinesAsync_WithDocuments_SortsAllKindsByDate()
    {
        await AddAsync(NewTask("Task", 3));
        await AddAsync(Planned("Expense", 1));
        await AddAsync(Expiring("Passport", 60), Expiring("Residence card", -5), Expiring("Insurance", 2));
        var needed = Expiring("Visa", 4);
        needed.Status = DocumentStatus.Needed;
        await AddAsync(needed);

        var deadlines = await GetDeadlinesAsync();

        Assert.Equal(
            [
                ("Residence card", DeadlineKind.Document),
                ("Expense", DeadlineKind.Expense),
                ("Insurance", DeadlineKind.Document),
                ("Task", DeadlineKind.Task),
                ("Passport", DeadlineKind.Document),
            ],
            deadlines.Select(deadline => (deadline.Title, deadline.Kind)));
    }

    [Theory]
    [InlineData("2027-03-16", CountdownTarget.Departure, 1)]
    [InlineData("2027-03-17", CountdownTarget.Departure, 0)]
    [InlineData("2027-03-18", CountdownTarget.ClassStart, 18)]
    [InlineData("2027-04-05", CountdownTarget.ClassStart, 0)]
    public void For_AroundTheDates_CountsDownToTheNextOne(string today, CountdownTarget target, int days)
    {
        var countdown = Countdown.For(Parse(today), Departure, ClassStart);

        Assert.Equal(new CountdownStep(target, days), countdown.Next);
    }

    [Fact]
    public void For_AfterClassStart_HasNothingLeft()
    {
        var countdown = Countdown.For(ClassStart.AddDays(1), Departure, ClassStart);

        Assert.True(countdown.HasDates);
        Assert.Null(countdown.Next);
    }

    [Fact]
    public void For_NoDates_SaysSo()
    {
        var countdown = Countdown.For(Today, null, null);

        Assert.False(countdown.HasDates);
        Assert.Null(countdown.Next);
    }

    [Fact]
    public void For_NoDepartureDate_CountsDownToClassStart()
    {
        var countdown = Countdown.For(ClassStart.AddDays(-2), null, ClassStart);

        Assert.Equal(new CountdownStep(CountdownTarget.ClassStart, 2), countdown.Next);
    }

    [Fact]
    public async Task GetCountdownAsync_DefaultSettings_CountsDownToDeparture()
    {
        var countdown = await _service.GetCountdownAsync(CancellationToken.None);

        Assert.Equal(
            new CountdownStep(CountdownTarget.Departure, Departure.DayNumber - Today.DayNumber),
            countdown.Next);
    }

    private static DateOnly Parse(string date) => DateOnly.Parse(date, CultureInfo.InvariantCulture);

    private RelocationTask NewTask(string title, int days) =>
        new() { Title = title, SectionId = _section.Id, DueDate = Today.AddDays(days) };

    private Expense Planned(string description, int days) => new()
    {
        Description = description,
        CategoryId = _category.Id,
        Bucket = ExpenseBucket.Relocation,
        Status = ExpenseStatus.Planned,
        Date = Today.AddDays(days),
        Planned = new Money(3_000m, Currency.JPY),
        CreatedAt = Now,
    };

    private static Document Expiring(string name, int days) =>
        new() { Name = name, Status = DocumentStatus.Have, ExpiryDate = Today.AddDays(days) };

    private async Task AddAsync(params object[] entities)
    {
        await using var context = _database.CreateDbContext();
        context.AddRange(entities);
        await context.SaveChangesAsync();
    }

    private Task<IReadOnlyList<Deadline>> GetDeadlinesAsync() =>
        _service.GetDeadlinesAsync(CancellationToken.None);
}
