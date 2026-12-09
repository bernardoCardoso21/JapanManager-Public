using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Features.Tasks;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Tests;

public sealed class TaskServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 8);

    private readonly TestDatabase _database = new();
    private readonly ExpenseService _expenses;
    private readonly TaskService _service;
    private readonly TaskSection _visa = new() { Name = "Visa", SortOrder = 1 };
    private readonly TaskSection _housing = new() { Name = "Housing", SortOrder = 2 };

    public TaskServiceTests()
    {
        var clock = new FixedTimeProvider(Now);
        _expenses = TestServices.CreateExpenseService(_database, clock);
        _service = new TaskService(_database, _expenses, new UserClock(clock, new SettingsService(_database)), clock);

        using var context = _database.CreateDbContext();
        context.TaskSections.AddRange(_visa, _housing);
        context.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    [Theory]
    [InlineData(-1, TaskUrgency.Overdue)]
    [InlineData(0, TaskUrgency.DueSoon)]
    [InlineData(7, TaskUrgency.DueSoon)]
    [InlineData(8, TaskUrgency.None)]
    public void GetUrgency_UnfinishedTaskAtBoundary_ReturnsExpected(int days, TaskUrgency expected)
    {
        var task = new RelocationTask { DueDate = Today.AddDays(days) };

        Assert.Equal(expected, TaskService.GetUrgency(task, Today));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void GetUrgency_DoneTask_IsNone(int days)
    {
        var task = new RelocationTask { DueDate = Today.AddDays(days), Status = RelocationTaskStatus.Done };

        Assert.Equal(TaskUrgency.None, TaskService.GetUrgency(task, Today));
    }

    [Fact]
    public void GetUrgency_NoDueDate_IsNone()
    {
        Assert.Equal(TaskUrgency.None, TaskService.GetUrgency(new RelocationTask(), Today));
    }

    [Fact]
    public async Task GetGroupsAsync_TodayInUserTimeZone_MarksUrgency()
    {
        await AddAsync("Yesterday", _visa, dueDate: Today.AddDays(-1));

        var groups = await GetGroupsAsync();

        Assert.Equal(TaskUrgency.Overdue, Assert.Single(groups[0].Tasks).Urgency);
    }

    [Fact]
    public async Task GetGroupsAsync_BySection_FollowsSortOrderAndKeepsEmptySections()
    {
        await AddAsync("Rent", _housing);

        var groups = await GetGroupsAsync();

        Assert.Equal(["Visa", "Housing"], groups.Select(group => group.Name));
        Assert.Empty(groups[0].Tasks);
    }

    [Fact]
    public async Task GetGroupsAsync_ByPhase_ListsAllFivePhases()
    {
        await AddAsync("Land", _visa, phase: TaskPhase.TravelAndArrival);

        var groups = await _service.GetGroupsAsync(TaskGrouping.Phase, new TaskFilter(), CancellationToken.None);

        Assert.Equal(5, groups.Count);
        Assert.Equal("Land", Assert.Single(groups[1].Tasks).Task.Title);
        Assert.Equal("Visa", groups[1].Tasks[0].SectionName);
    }

    [Fact]
    public async Task GetGroupsAsync_WithinGroup_OrdersByDoneThenDueDateThenPriorityThenTitle()
    {
        await AddAsync("Done early", _visa, dueDate: Today, status: RelocationTaskStatus.Done);
        await AddAsync("Undated", _visa, priority: TaskPriority.High);
        await AddAsync("Later", _visa, dueDate: Today.AddDays(5), priority: TaskPriority.High);
        await AddAsync("Soon low", _visa, dueDate: Today.AddDays(1), priority: TaskPriority.Low);
        await AddAsync("Soon high b", _visa, dueDate: Today.AddDays(1), priority: TaskPriority.High);
        await AddAsync("Soon high a", _visa, dueDate: Today.AddDays(1), priority: TaskPriority.High);

        var groups = await GetGroupsAsync();

        Assert.Equal(
            ["Soon high a", "Soon high b", "Soon low", "Later", "Undated", "Done early"],
            groups[0].Tasks.Select(item => item.Task.Title));
    }

    [Fact]
    public async Task GetGroupsAsync_MixedGroup_RoundsProgressDownAndIgnoresFilters()
    {
        await AddAsync("A", _visa, status: RelocationTaskStatus.Done);
        await AddAsync("B", _visa, status: RelocationTaskStatus.Done);
        await AddAsync("C", _visa);

        var groups = await _service.GetGroupsAsync(
            TaskGrouping.Section,
            new TaskFilter(RelocationTaskStatus.Todo),
            CancellationToken.None);

        var group = Assert.Single(groups);
        Assert.Equal(66, group.Progress);
        Assert.Equal("C", Assert.Single(group.Tasks).Task.Title);
    }

    [Fact]
    public async Task GetGroupsAsync_EmptyAndFullyDoneGroups_HaveNoPercentageAndFullPercentage()
    {
        await AddAsync("A", _visa, status: RelocationTaskStatus.Done);

        var groups = await GetGroupsAsync();

        Assert.Equal(100, groups[0].Progress);
        Assert.Null(groups[1].Progress);
    }

    [Fact]
    public async Task GetGroupsAsync_PhaseFilter_HidesOtherPhases()
    {
        await AddAsync("Now", _visa);
        await AddAsync("Later", _housing, phase: TaskPhase.Settled);

        var groups = await _service.GetGroupsAsync(
            TaskGrouping.Section,
            new TaskFilter(Phase: TaskPhase.Settled),
            CancellationToken.None);

        Assert.Equal("Housing", Assert.Single(groups).Name);
    }

    [Fact]
    public async Task SaveAsync_MovedToDone_SetsCompletedAt()
    {
        var task = await AddAsync("A", _visa);
        task.Status = RelocationTaskStatus.Done;

        await _service.SaveAsync(task, null, CancellationToken.None);

        Assert.Equal(Now, (await FindAsync(task.Id)).CompletedAt);
    }

    [Fact]
    public async Task SaveAsync_MovedOutOfDone_ClearsCompletedAt()
    {
        var task = await AddAsync("A", _visa, status: RelocationTaskStatus.Done);
        task.Status = RelocationTaskStatus.Waiting;

        await _service.SaveAsync(task, null, CancellationToken.None);

        Assert.Null((await FindAsync(task.Id)).CompletedAt);
    }

    [Fact]
    public async Task SaveAsync_EditingDoneTask_KeepsCompletedAtAndCreatedAt()
    {
        var earlier = Now.AddDays(-3);
        var task = new RelocationTask
        {
            Title = "A",
            SectionId = _visa.Id,
            Status = RelocationTaskStatus.Done,
            CompletedAt = earlier,
            CreatedAt = earlier,
        };
        await using (var context = _database.CreateDbContext())
        {
            context.Tasks.Add(task);
            await context.SaveChangesAsync();
        }

        task.Title = "B";
        await _service.SaveAsync(task, null, CancellationToken.None);

        var saved = await FindAsync(task.Id);
        Assert.Equal("B", saved.Title);
        Assert.Equal(earlier, saved.CompletedAt);
        Assert.Equal(earlier, saved.CreatedAt);
    }

    [Fact]
    public async Task SaveAsync_NewTask_TrimsTextAndSetsCreatedAt()
    {
        var task = new RelocationTask { Title = "  A  ", SectionId = _visa.Id, Notes = "  ", Link = "" };

        Assert.Empty(await _service.SaveAsync(task, null, CancellationToken.None));

        var saved = await FindAsync(task.Id);
        Assert.Equal("A", saved.Title);
        Assert.Null(saved.Notes);
        Assert.Null(saved.Link);
        Assert.Equal(Now, saved.CreatedAt);
    }

    [Fact]
    public async Task SetDoneAsync_CheckedThenUnchecked_SetsAndClearsCompletedAt()
    {
        var task = await AddAsync("A", _visa, status: RelocationTaskStatus.Doing);

        await _service.SetDoneAsync(task.Id, true, null, CancellationToken.None);
        var done = await FindAsync(task.Id);
        await _service.SetDoneAsync(task.Id, false, null, CancellationToken.None);
        var reopened = await FindAsync(task.Id);

        Assert.Equal(RelocationTaskStatus.Done, done.Status);
        Assert.Equal(Now, done.CompletedAt);
        Assert.Equal(RelocationTaskStatus.Todo, reopened.Status);
        Assert.Null(reopened.CompletedAt);
    }

    [Fact]
    public async Task SaveAsync_MissingTitleAndSection_IsRejected()
    {
        var errors = await _service.SaveAsync(new RelocationTask { Title = " " }, null, CancellationToken.None);

        Assert.Equal(
            [nameof(RelocationTask.Title), nameof(RelocationTask.SectionId)],
            errors.Select(error => error.Field));
        await using var context = _database.CreateDbContext();
        Assert.Empty(await context.Tasks.ToListAsync());
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://example.com/file")]
    [InlineData("file:///c:/secret.txt")]
    [InlineData("example.com")]
    [InlineData("/relative/path")]
    public async Task SaveAsync_UnsafeLink_IsRejected(string link)
    {
        var task = new RelocationTask { Title = "A", SectionId = _visa.Id, Link = link };

        var errors = await _service.SaveAsync(task, null, CancellationToken.None);

        Assert.Equal(nameof(RelocationTask.Link), Assert.Single(errors).Field);
    }

    [Theory]
    [InlineData("http://example.com")]
    [InlineData("https://example.com/path?q=1")]
    public async Task SaveAsync_WebLink_IsAccepted(string link)
    {
        var task = new RelocationTask { Title = "A", SectionId = _visa.Id, Link = link };

        Assert.Empty(await _service.SaveAsync(task, null, CancellationToken.None));
    }

    [Fact]
    public async Task DeleteAsync_ExistingTask_RemovesIt()
    {
        var task = await AddAsync("A", _visa);

        await _service.DeleteAsync(task.Id, CancellationToken.None);

        Assert.Null(await _service.FindAsync(task.Id, CancellationToken.None));
    }

    [Fact]
    public async Task SetDoneAsync_PaymentAccepted_CompletesTaskAndPaysExpense()
    {
        var (task, expenseId) = await AddLinkedAsync();
        var payment = await StartPaymentAsync(expenseId);
        payment.Amount = 580_000m;

        Assert.Empty(await _service.SetDoneAsync(task.Id, true, payment, CancellationToken.None));

        Assert.Equal(RelocationTaskStatus.Done, (await FindAsync(task.Id)).Status);
        var expense = await FindExpenseAsync(expenseId);
        Assert.Equal(ExpenseStatus.Paid, expense.Status);
        Assert.Equal(new Money(580_000m, Currency.JPY), expense.Actual);
    }

    [Fact]
    public async Task SetDoneAsync_PaymentDeclined_CompletesOnlyTask()
    {
        var (task, expenseId) = await AddLinkedAsync();

        Assert.Empty(await _service.SetDoneAsync(task.Id, true, null, CancellationToken.None));

        Assert.Equal(RelocationTaskStatus.Done, (await FindAsync(task.Id)).Status);
        Assert.Equal(ExpenseStatus.Planned, (await FindExpenseAsync(expenseId)).Status);
    }

    [Fact]
    public async Task SetDoneAsync_InvalidPayment_ChangesNeither()
    {
        var (task, expenseId) = await AddLinkedAsync();
        var payment = await StartPaymentAsync(expenseId);
        payment.Amount = 0m;

        Assert.NotEmpty(await _service.SetDoneAsync(task.Id, true, payment, CancellationToken.None));

        Assert.Equal(RelocationTaskStatus.Todo, (await FindAsync(task.Id)).Status);
        Assert.Equal(ExpenseStatus.Planned, (await FindExpenseAsync(expenseId)).Status);
    }

    [Fact]
    public async Task SaveAsync_MovedToDoneWithPayment_SavesBoth()
    {
        var (task, expenseId) = await AddLinkedAsync();
        task.Status = RelocationTaskStatus.Done;

        Assert.Empty(await _service.SaveAsync(task, await StartPaymentAsync(expenseId), CancellationToken.None));

        Assert.Equal(Now, (await FindAsync(task.Id)).CompletedAt);
        Assert.Equal(ExpenseStatus.Paid, (await FindExpenseAsync(expenseId)).Status);
    }

    [Fact]
    public async Task SaveAsync_InvalidTaskWithPayment_ChangesNeither()
    {
        var (task, expenseId) = await AddLinkedAsync();
        var payment = await StartPaymentAsync(expenseId);
        task.Title = "";
        task.Status = RelocationTaskStatus.Done;

        Assert.NotEmpty(await _service.SaveAsync(task, payment, CancellationToken.None));

        Assert.Equal(RelocationTaskStatus.Todo, (await FindAsync(task.Id)).Status);
        Assert.Equal(ExpenseStatus.Planned, (await FindExpenseAsync(expenseId)).Status);
    }

    [Fact]
    public async Task SaveAsync_UnknownExpense_IsRejected()
    {
        var task = new RelocationTask { Title = "A", SectionId = _visa.Id, PlannedExpenseId = Guid.NewGuid() };

        var error = Assert.Single(await _service.SaveAsync(task, null, CancellationToken.None));

        Assert.Equal(nameof(RelocationTask.PlannedExpenseId), error.Field);
    }

    [Fact]
    public async Task GetGroupsAsync_LinkedTask_IncludesExpense()
    {
        var (_, expenseId) = await AddLinkedAsync();
        await AddAsync("Unlinked", _visa);

        var tasks = (await GetGroupsAsync())[0].Tasks;

        Assert.Equal(expenseId, tasks.Single(item => item.Task.Title == "Pay tuition").LinkedExpense?.Id);
        Assert.Null(tasks.Single(item => item.Task.Title == "Unlinked").LinkedExpense);
    }

    [Fact]
    public async Task DeleteExpense_LinkedToTask_ClearsLinkAndKeepsTask()
    {
        var (task, expenseId) = await AddLinkedAsync();

        await _expenses.DeleteAsync(expenseId, CancellationToken.None);

        Assert.Null((await FindAsync(task.Id)).PlannedExpenseId);
    }

    private async Task<(RelocationTask Task, Guid ExpenseId)> AddLinkedAsync()
    {
        var category = new Category { Name = "Tuition", SortOrder = 1 };
        await using (var context = _database.CreateDbContext())
        {
            context.Categories.Add(category);
            await context.SaveChangesAsync();
        }

        var expense = new ExpenseInput
        {
            Date = Today.AddDays(10),
            Description = "1st instalment",
            CategoryId = category.Id,
            Currency = Currency.JPY,
            PlannedAmount = 577_500m,
        };
        Assert.Empty(await _expenses.SaveAsync(expense, CancellationToken.None));

        var task = new RelocationTask { Title = "Pay tuition", SectionId = _visa.Id, PlannedExpenseId = expense.Id };
        Assert.Empty(await _service.SaveAsync(task, null, CancellationToken.None));
        return (task, expense.Id);
    }

    private async Task<ExpensePayment> StartPaymentAsync(Guid expenseId)
    {
        var payment = Assert.IsType<ExpensePayment>(
            await _expenses.StartPaymentAsync(expenseId, CancellationToken.None));
        payment.Method = PaymentMethod.WiseTransfer;
        return payment;
    }

    private async Task<Expense> FindExpenseAsync(Guid id)
    {
        await using var context = _database.CreateDbContext();
        return await context.Expenses.AsNoTracking().SingleAsync(expense => expense.Id == id);
    }

    private Task<IReadOnlyList<TaskGroup>> GetGroupsAsync() =>
        _service.GetGroupsAsync(TaskGrouping.Section, new TaskFilter(), CancellationToken.None);

    private async Task<RelocationTask> AddAsync(
        string title,
        TaskSection section,
        DateOnly? dueDate = null,
        RelocationTaskStatus status = RelocationTaskStatus.Todo,
        TaskPriority priority = TaskPriority.Medium,
        TaskPhase phase = TaskPhase.PreDeparture)
    {
        var task = new RelocationTask
        {
            Title = title,
            SectionId = section.Id,
            DueDate = dueDate,
            Status = status,
            Priority = priority,
            Phase = phase,
        };
        Assert.Empty(await _service.SaveAsync(task, null, CancellationToken.None));
        return task;
    }

    private async Task<RelocationTask> FindAsync(Guid id) =>
        Assert.IsType<RelocationTask>(await _service.FindAsync(id, CancellationToken.None));
}
