using JapanManager.Web.Features.Budget;
using JapanManager.Web.Features.Documents;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Features.Savings;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Features.Study;
using JapanManager.Web.Features.Tasks;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Tests;

public sealed class SeedImporterTests : IDisposable
{
    private const string Valid = """
        {
          "taskSections": ["Visa", "Housing"],
          "tasks": [
            { "title": "Apply", "section": "visa", "priority": "High", "dueDate": "2027-01-31" },
            { "title": "Move in", "section": "Housing", "phase": "FirstWeeks", "notes": "Bring keys" }
          ]
        }
        """;

    private const string ValidExpenses = """
        {
          "categories": [{ "name": "School" }, { "name": "Food", "countsTowardDaily": true }],
          "expenses": [
            {
              "description": "Tuition", "date": "2027-02-25", "category": "school",
              "currency": "JPY", "plannedAmount": 577500, "task": "Apply"
            },
            {
              "description": "Fee", "date": "2026-09-01", "category": "School", "status": "Paid",
              "currency": "JPY", "plannedAmount": 40000, "actualAmount": 40000, "paymentMethod": "BankTransfer"
            }
          ]
        }
        """;

    // The amounts of section 11 of the requirements.
    private const string ValidBudgets = """
        {
          "categories": [
            { "name": "Food" }, { "name": "Transport" }, { "name": "Mobile & Internet" },
            { "name": "Health & Insurance" }, { "name": "Pension & Tax" }, { "name": "Gym" },
            { "name": "Volleyball" }, { "name": "Flesh and Blood" }, { "name": "Misc" }
          ],
          "monthlyBudgets": [
            { "category": "food", "month": "2027-04-01", "currency": "JPY", "amount": 60800 },
            { "category": "Transport", "month": "2027-04-01", "currency": "JPY", "amount": 24320 },
            { "category": "Mobile & Internet", "month": "2027-04-01", "currency": "JPY", "amount": 2000 },
            { "category": "Health & Insurance", "month": "2027-04-01", "currency": "JPY", "amount": 2000 },
            { "category": "Pension & Tax", "month": "2027-04-01", "currency": "JPY", "amount": 0, "reason": "Deferred" },
            { "category": "Gym", "month": "2027-04-01", "currency": "JPY", "amount": 9000 },
            { "category": "Volleyball", "month": "2027-04-01", "currency": "JPY", "amount": 4000 },
            { "category": "Flesh and Blood", "month": "2027-04-01", "currency": "JPY", "amount": 8000 },
            { "category": "Misc", "month": "2027-04-01", "currency": "JPY", "amount": 15000 }
          ]
        }
        """;

    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();
    private readonly string _path = Path.GetTempFileName();
    private readonly BudgetService _budgetService;
    private readonly SeedImporter _importer;

    public SeedImporterTests()
    {
        var clock = new FixedTimeProvider(Now);
        _budgetService = new BudgetService(_database, new SettingsService(_database), clock);
        _importer = new SeedImporter(
            _database,
            TestServices.CreateExpenseService(
                _database,
                clock,
                StubHttpMessageHandler.Returning(TestServices.RateBody(new DateOnly(2026, 9, 1), "171.5"))),
            _budgetService,
            new UserClock(clock, new SettingsService(_database)),
            clock);
    }

    public void Dispose()
    {
        _database.Dispose();
        File.Delete(_path);
    }

    [Fact]
    public async Task ImportAsync_EmptyDatabase_AddsSectionsAndTasksWithDefaults()
    {
        var result = await ImportAsync(Valid);

        Assert.Empty(result.Errors);
        Assert.Equal((2, 2), (result.Sections, result.Tasks));
        await using var context = _database.CreateDbContext();
        var sections = await context.TaskSections.OrderBy(section => section.SortOrder).ToListAsync();
        Assert.Equal(["Visa", "Housing"], sections.Select(section => section.Name));

        var apply = await context.Tasks.SingleAsync(task => task.Title == "Apply");
        Assert.Equal(sections[0].Id, apply.SectionId);
        Assert.Equal(TaskPhase.PreDeparture, apply.Phase);
        Assert.Equal(TaskPriority.High, apply.Priority);
        Assert.Equal(RelocationTaskStatus.Todo, apply.Status);
        Assert.Equal(new DateOnly(2027, 1, 31), apply.DueDate);
        Assert.Equal(Now, apply.CreatedAt);
    }

    [Fact]
    public async Task ImportAsync_RunTwice_GivesSameRows()
    {
        await ImportAsync(Valid);
        var first = await RowsAsync();

        var result = await ImportAsync(Valid);

        Assert.Equal((0, 0), (result.Sections, result.Tasks));
        Assert.Equal(first, await RowsAsync());
    }

    [Fact]
    public async Task ImportAsync_SectionsAlreadyFilled_AddsOnlyTasks()
    {
        await using (var context = _database.CreateDbContext())
        {
            context.TaskSections.AddRange(
                new TaskSection { Name = "Visa", SortOrder = 1 },
                new TaskSection { Name = "Housing", SortOrder = 2 });
            await context.SaveChangesAsync();
        }

        var result = await ImportAsync(Valid);

        Assert.Equal((0, 2), (result.Sections, result.Tasks));
    }

    [Theory]
    [InlineData("""{ "title": "Bad", "section": "Nope" }""")]
    [InlineData("""{ "title": "", "section": "Visa" }""")]
    [InlineData("""{ "title": "Bad", "section": "Visa", "link": "javascript:alert(1)" }""")]
    [InlineData("""{ "title": "Bad", "section": "Visa", "phase": "Never" }""")]
    [InlineData("""{ "title": "Bad", "section": "Visa", "phase": 9 }""")]
    [InlineData("""{ "title": "Bad", "section": "Visa", "dueDat": "2027-01-31" }""")]
    public async Task ImportAsync_InvalidRow_ImportsNothing(string row)
    {
        var json = $$"""{ "taskSections": ["Visa"], "tasks": [{ "title": "Good", "section": "Visa" }, {{row}}] }""";

        var result = await ImportAsync(json);

        Assert.NotEmpty(result.Errors);
        Assert.Empty(await RowsAsync());
    }

    [Fact]
    public async Task ImportAsync_DuplicateSectionNames_ImportsNothing()
    {
        var result = await ImportAsync("""{ "taskSections": ["Visa", "visa"], "tasks": [] }""");

        Assert.NotEmpty(result.Errors);
        Assert.Empty(await RowsAsync());
    }

    [Fact]
    public async Task ImportAsync_ExpensesAfterTasks_AddsThemAndLinksExistingTask()
    {
        await ImportAsync(Valid);

        var result = await ImportAsync(ValidExpenses);

        Assert.Empty(result.Errors);
        Assert.Equal((2, 2), (result.Categories, result.Expenses));
        await using var context = _database.CreateDbContext();
        var categories = await context.Categories.OrderBy(category => category.SortOrder).ToListAsync();
        Assert.Equal([("School", false), ("Food", true)], categories.Select(row => (row.Name, row.CountsTowardDaily)));

        var tuition = await context.Expenses.SingleAsync(expense => expense.Description == "Tuition");
        Assert.Equal(new Money(577_500m, Currency.JPY), tuition.Planned);
        Assert.Equal(ExpenseStatus.Planned, tuition.Status);
        Assert.Equal(ExpenseBucket.Relocation, tuition.Bucket);
        Assert.Equal(tuition.Id, (await context.Tasks.SingleAsync(task => task.Title == "Apply")).PlannedExpenseId);

        var fee = await context.Expenses.SingleAsync(expense => expense.Description == "Fee");
        Assert.Equal(ExpenseStatus.Paid, fee.Status);
        Assert.Equal(171.5m, fee.RateEurJpy);
        Assert.Equal(Now, fee.CreatedAt);
    }

    [Fact]
    public async Task ImportAsync_ExpensesRunTwice_AddsNothing()
    {
        await ImportAsync(Valid);
        await ImportAsync(ValidExpenses);

        var result = await ImportAsync(ValidExpenses);

        Assert.Empty(result.Errors);
        Assert.Equal((0, 0), (result.Categories, result.Expenses));
        await using var context = _database.CreateDbContext();
        Assert.Equal(2, await context.Expenses.CountAsync());
    }

    [Theory]
    [InlineData("School", "\"date\": \"2027-01-01\", \"currency\": \"EUR\", \"plannedAmount\": 5, \"task\": \"Nope\"")]
    [InlineData("Nope", "\"date\": \"2027-01-01\", \"currency\": \"EUR\", \"plannedAmount\": 5")]
    [InlineData("School", "\"date\": \"2027-01-01\", \"currency\": \"EUR\"")]
    [InlineData("School", "\"date\": \"2027-01-01\", \"plannedAmount\": 5")]
    [InlineData("School", "\"currency\": \"EUR\", \"plannedAmount\": 5")]
    [InlineData("School", "\"date\": \"2027-01-01\", \"currency\": \"JPY\", \"plannedAmount\": 5.5")]
    public async Task ImportAsync_InvalidExpense_ImportsNothing(string category, string fields)
    {
        var result = await ImportAsync(
            $$"""
            {
              "categories": [{ "name": "School" }],
              "expenses": [{ "description": "Bad", "category": "{{category}}", {{fields}} }]
            }
            """);

        Assert.NotEmpty(result.Errors);
        await using var context = _database.CreateDbContext();
        Assert.False(await context.Categories.AnyAsync());
        Assert.False(await context.Expenses.AnyAsync());
    }

    [Fact]
    public async Task ImportAsync_MonthlyBudgetsRunTwice_AddsThemOnceWithHistory()
    {
        var first = await ImportAsync(ValidBudgets);
        var second = await ImportAsync(ValidBudgets);

        Assert.Empty(first.Errors);
        Assert.Equal((9, 0), (first.MonthlyBudgets, second.MonthlyBudgets));
        var april = await _budgetService.GetMonthAsync(new DateOnly(2027, 4, 1), CancellationToken.None);
        Assert.Equal(new Money(125_120m, Currency.JPY), april.Budget(Currency.JPY));
        var pension = april.Items.Single(item => item.Category.Name == "Pension & Tax");
        Assert.Equal("Deferred", pension.Budget?.Reason);
        await using var context = _database.CreateDbContext();
        Assert.Equal(9, await context.MonthlyBudgetChanges.CountAsync());
    }

    [Fact]
    public async Task ImportAsync_SameBudgetInLaterMonth_CountsWhatItSaves()
    {
        var result = await ImportAsync(
            """
            {
              "categories": [{ "name": "Food" }],
              "monthlyBudgets": [
                { "category": "Food", "month": "2027-04-01", "currency": "JPY", "amount": 50000 },
                { "category": "Food", "month": "2027-06-01", "currency": "JPY", "amount": 50000 }
              ]
            }
            """);

        Assert.Empty(result.Errors);
        await using var context = _database.CreateDbContext();
        Assert.Equal(2, result.MonthlyBudgets);
        Assert.Equal(2, await context.MonthlyBudgets.CountAsync());
    }

    [Theory]
    [InlineData("""{ "category": "Nope", "month": "2027-04-01", "currency": "JPY", "amount": 5 }""")]
    [InlineData("""{ "category": "Food", "month": "2027-04-02", "currency": "JPY", "amount": 5 }""")]
    [InlineData("""{ "category": "Food", "month": "2027-04-01", "currency": "JPY", "amount": -5 }""")]
    [InlineData("""{ "category": "Food", "month": "2027-04-01", "currency": "JPY" }""")]
    [InlineData("""{ "category": "Food", "month": "2027-05-01", "currency": "JPY", "amount": 5 }""")]
    public async Task ImportAsync_InvalidMonthlyBudget_ImportsNothing(string row)
    {
        var result = await ImportAsync(
            $$"""
            {
              "categories": [{ "name": "Food" }],
              "monthlyBudgets": [
                { "category": "Food", "month": "2027-05-01", "currency": "JPY", "amount": 9 },
                {{row}}
              ]
            }
            """);

        Assert.NotEmpty(result.Errors);
        await using var context = _database.CreateDbContext();
        Assert.False(await context.Categories.AnyAsync());
        Assert.False(await context.MonthlyBudgets.AnyAsync());
    }

    [Fact]
    public async Task ImportAsync_AccountsAndGoalRunTwice_AddsThemOnce()
    {
        const string json = """
            {
              "accounts": [
                { "name": "Bank", "currency": "EUR" },
                { "name": "Broker", "currency": "EUR", "type": "Investment" },
                { "name": "Wallet JPY", "currency": "JPY" }
              ],
              "savingsGoal": { "name": "Move", "currency": "EUR", "target": 40000, "targetDate": "2027-02-28" }
            }
            """;

        var first = await ImportAsync(json);
        var second = await ImportAsync(json);

        Assert.Empty(first.Errors);
        Assert.Equal((3, 1), (first.Accounts, first.Goals));
        Assert.Equal((0, 0), (second.Accounts, second.Goals));
        await using var context = _database.CreateDbContext();
        var broker = await context.Accounts.SingleAsync(account => account.Name == "Broker");
        Assert.Equal((AccountType.Investment, true), (broker.Type, broker.Active));
        var goal = await context.SavingsGoals.SingleAsync();
        Assert.Equal(new Money(40_000m, Currency.EUR), goal.Target);
        Assert.Equal(new DateOnly(2027, 2, 28), goal.TargetDate);
    }

    [Theory]
    [InlineData("""{ "accounts": [{ "name": "", "currency": "EUR" }] }""")]
    [InlineData("""{ "accounts": [{ "name": "A", "currency": "EUR" }, { "name": "a", "currency": "JPY" }] }""")]
    [InlineData("""{ "accounts": [{ "name": "A" }] }""")]
    [InlineData("""{ "savingsGoal": { "name": "Move", "currency": "EUR", "target": 0, "targetDate": "2027-02-28" } }""")]
    [InlineData("""{ "savingsGoal": { "name": "Move", "currency": "EUR", "target": 5 } }""")]
    public async Task ImportAsync_InvalidSavings_ImportsNothing(string json)
    {
        var result = await ImportAsync(json);

        Assert.NotEmpty(result.Errors);
        await using var context = _database.CreateDbContext();
        Assert.False(await context.Accounts.AnyAsync());
        Assert.False(await context.SavingsGoals.AnyAsync());
    }

    [Fact]
    public async Task ImportAsync_DocumentsRunTwice_AddsThemOnceAsNeeded()
    {
        const string json = """
            {
              "documents": [
                { "name": " Passport ", "category": "Identity", "notes": "Renewal in January" },
                {
                  "name": "Lease", "category": "Housing", "status": "Have",
                  "issueDate": "2027-04-01", "expiryDate": "2028-03-31", "location": "Desk"
                }
              ]
            }
            """;

        var first = await ImportAsync(json);
        var second = await ImportAsync(json);

        Assert.Empty(first.Errors);
        Assert.Equal((2, 0), (first.Documents, second.Documents));
        await using var context = _database.CreateDbContext();
        var documents = await context.Documents.OrderBy(document => document.Name).ToListAsync();
        Assert.Equal(
            [("Lease", DocumentStatus.Have, "Desk"), ("Passport", DocumentStatus.Needed, null)],
            documents.Select(document => (document.Name, document.Status, document.Location)));
    }

    [Theory]
    [InlineData("""{ "name": "", "category": "Identity" }""")]
    [InlineData("""{ "name": "Passport" }""")]
    [InlineData("""{ "name": "Passport", "category": "Identity", "number": "X1" }""")]
    [InlineData("""{ "name": "Passport", "category": "Identity", "issueDate": "2027-01-02", "expiryDate": "2027-01-01" }""")]
    public async Task ImportAsync_InvalidDocument_ImportsNothing(string row)
    {
        var result = await ImportAsync($$"""{ "taskSections": ["Visa"], "documents": [{{row}}] }""");

        Assert.NotEmpty(result.Errors);
        await using var context = _database.CreateDbContext();
        Assert.Empty(await context.TaskSections.ToListAsync());
        Assert.Empty(await context.Documents.ToListAsync());
    }

    [Fact]
    public async Task ImportAsync_StudyActivitiesRunTwice_AddsThemOnceInOrder()
    {
        const string json = """{ "studyActivities": [" Class (school) ", "Anki/SRS", "読解 (dokkai)"] }""";

        var first = await ImportAsync(json);
        var second = await ImportAsync(json);

        Assert.Empty(first.Errors);
        Assert.Equal((3, 0), (first.StudyActivities, second.StudyActivities));
        await using var context = _database.CreateDbContext();
        var activities = await context.StudyActivities.OrderBy(activity => activity.SortOrder).ToListAsync();
        Assert.Equal(["Class (school)", "Anki/SRS", "読解 (dokkai)"], activities.Select(activity => activity.Name));
    }

    [Theory]
    [InlineData("""["Anki", "anki"]""")]
    [InlineData("""["Anki", " "]""")]
    public async Task ImportAsync_InvalidStudyActivities_ImportsNothing(string names)
    {
        var result = await ImportAsync($$"""{ "taskSections": ["Visa"], "studyActivities": {{names}} }""");

        Assert.NotEmpty(result.Errors);
        await using var context = _database.CreateDbContext();
        Assert.Empty(await context.TaskSections.ToListAsync());
        Assert.Empty(await context.StudyActivities.ToListAsync());
    }

    [Fact]
    public async Task ImportAsync_MissingFile_ReportsPath()
    {
        var missing = _path + ".missing";

        var result = await _importer.ImportAsync(missing, CancellationToken.None);

        Assert.Contains(missing, Assert.Single(result.Errors));
    }

    [Fact]
    public async Task ImportAsync_CommittedSampleFile_Succeeds()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "JapanManager.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        var result = await _importer.ImportAsync(
            Path.Combine(directory.FullName, "seed", "seed.sample.json"),
            CancellationToken.None);

        Assert.Empty(result.Errors);
        Assert.True(result is { Sections: > 0, Tasks: > 0, Categories: > 0, Expenses: > 0, MonthlyBudgets: > 0, Accounts: > 0, Goals: 1, Documents: > 0, StudyActivities: > 0 });
    }

    private async Task<SeedResult> ImportAsync(string json)
    {
        await File.WriteAllTextAsync(_path, json);
        return await _importer.ImportAsync(_path, CancellationToken.None);
    }

    private async Task<List<(Guid, string)>> RowsAsync()
    {
        await using var context = _database.CreateDbContext();
        var sections = await context.TaskSections.Select(section => new { section.Id, section.Name }).ToListAsync();
        var tasks = await context.Tasks.Select(task => new { task.Id, task.Title }).ToListAsync();
        return sections.Select(section => (section.Id, section.Name))
            .Concat(tasks.Select(task => (task.Id, task.Title)))
            .OrderBy(row => row.Item1)
            .ToList();
    }
}
