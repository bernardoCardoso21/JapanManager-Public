using System.Text.Json;
using System.Text.Json.Serialization;
using JapanManager.Web.Data;
using JapanManager.Web.Features.Budget;
using JapanManager.Web.Features.Documents;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Features.Savings;
using JapanManager.Web.Features.Study;
using JapanManager.Web.Features.Tasks;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Services;

public sealed record SeedResult(
    int Sections,
    int Tasks,
    int Categories,
    int Expenses,
    int MonthlyBudgets,
    int Accounts,
    int Goals,
    int Documents,
    int StudyActivities,
    IReadOnlyList<string> Errors);

public class SeedImporter(
    IDbContextFactory<AppDbContext> contextFactory,
    ExpenseService expenseService,
    BudgetService budgetService,
    UserClock userClock,
    TimeProvider timeProvider)
{
    // Unknown properties are rejected so that a misspelled one can't silently drop a due date.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
    };

    public async Task<SeedResult> ImportAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return Failed($"Seed file not found: {path}");
        }

        SeedFile? seed;
        try
        {
            await using var stream = File.OpenRead(path);
            seed = await JsonSerializer.DeserializeAsync<SeedFile>(stream, JsonOptions, cancellationToken);
        }
        catch (JsonException exception)
        {
            return Failed($"The seed file isn't valid: {exception.Message}");
        }

        if (seed is null)
        {
            return Failed("The seed file is empty.");
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var errors = new List<string>();

        var sections = await context.TaskSections.ToListAsync(cancellationToken);
        var newSections = sections.Count == 0 ? CreateSections(seed, errors) : [];
        sections.AddRange(newSections);

        var tasks = await context.Tasks.ToListAsync(cancellationToken);
        var newTasks = tasks.Count == 0 ? CreateTasks(seed, sections, errors) : [];
        tasks.AddRange(newTasks);

        var categories = await context.Categories.ToListAsync(cancellationToken);
        var newCategories = categories.Count == 0 ? CreateCategories(seed, errors) : [];
        categories.AddRange(newCategories);

        var today = await userClock.GetTodayAsync(cancellationToken);
        var newExpenses = await context.Expenses.AnyAsync(cancellationToken)
            ? []
            : ReadExpenses(seed, categories, tasks, today, errors);
        var newBudgets = await context.MonthlyBudgets.AnyAsync(cancellationToken)
            ? []
            : ReadMonthlyBudgets(seed, categories, errors);
        var newAccounts = await context.Accounts.AnyAsync(cancellationToken) ? [] : CreateAccounts(seed, errors);
        var newGoal = await context.SavingsGoals.AnyAsync(cancellationToken) ? null : CreateGoal(seed, errors);
        var newDocuments = await context.Documents.AnyAsync(cancellationToken) ? [] : CreateDocuments(seed, errors);
        var newStudyActivities = await context.StudyActivities.AnyAsync(cancellationToken)
            ? []
            : CreateStudyActivities(seed, errors);

        if (errors.Count > 0)
        {
            return new SeedResult(0, 0, 0, 0, 0, 0, 0, 0, 0, errors);
        }

        context.TaskSections.AddRange(newSections);
        context.Tasks.AddRange(newTasks);
        context.Categories.AddRange(newCategories);
        foreach (var (input, task) in newExpenses)
        {
            context.Expenses.Add(await expenseService.CreateAsync(input, cancellationToken));
            if (task is not null)
            {
                task.PlannedExpenseId = input.Id;
            }
        }

        foreach (var inputs in newBudgets.GroupBy(input => input.CategoryId))
        {
            var budgets = new List<MonthlyBudget>();
            foreach (var input in inputs.OrderBy(input => input.Month))
            {
                budgetService.Apply(context, budgets, input);
            }
        }

        context.Accounts.AddRange(newAccounts);
        if (newGoal is not null)
        {
            context.SavingsGoals.Add(newGoal);
        }

        context.Documents.AddRange(newDocuments);
        context.StudyActivities.AddRange(newStudyActivities);

        // A single save is one transaction.
        await context.SaveChangesAsync(cancellationToken);
        return new SeedResult(
            newSections.Count,
            newTasks.Count,
            newCategories.Count,
            newExpenses.Count,
            newBudgets.Count,
            newAccounts.Count,
            newGoal is null ? 0 : 1,
            newDocuments.Count,
            newStudyActivities.Count,
            errors);
    }

    private static SeedResult Failed(string error) => new(0, 0, 0, 0, 0, 0, 0, 0, 0, [error]);

    private static List<TaskSection> CreateSections(SeedFile seed, List<string> errors)
    {
        var names = seed.TaskSections.Select(name => name.Trim()).ToList();
        ValidateNames(names, "task section", errors);
        return names.Select((name, index) => new TaskSection { Name = name, SortOrder = index + 1 }).ToList();
    }

    private static List<Category> CreateCategories(SeedFile seed, List<string> errors)
    {
        var categories = seed.Categories
            .Select((row, index) => new Category
            {
                Name = row.Name.Trim(),
                CountsTowardDaily = row.CountsTowardDaily,
                SortOrder = index + 1,
            })
            .ToList();
        ValidateNames(categories.Select(category => category.Name).ToList(), "category", errors);
        return categories;
    }

    private static List<Account> CreateAccounts(SeedFile seed, List<string> errors)
    {
        var accounts = seed.Accounts
            .Select(row => new Account { Name = row.Name.Trim(), Currency = row.Currency, Type = row.Type })
            .ToList();
        ValidateNames(accounts.Select(account => account.Name).ToList(), "account", errors);
        return accounts;
    }

    private static SavingsGoal? CreateGoal(SeedFile seed, List<string> errors)
    {
        if (seed.SavingsGoal is not { } row)
        {
            return null;
        }

        var input = new SavingsGoalInput
        {
            Name = row.Name,
            Currency = row.Currency,
            Target = row.Target,
            TargetDate = row.TargetDate,
        };
        var invalid = SavingsService.Validate(input);
        errors.AddRange(invalid.Select(error => $"Savings goal, {error.Field}: {error.Message}"));
        return invalid.Count > 0
            ? null
            : new SavingsGoal
            {
                Name = row.Name.Trim(),
                Target = new Money(row.Target, row.Currency),
                TargetDate = row.TargetDate,
            };
    }

    private static List<Document> CreateDocuments(SeedFile seed, List<string> errors)
    {
        var documents = seed.Documents
            .Select(row => new Document
            {
                Name = row.Name.Trim(),
                Category = row.Category,
                Status = row.Status,
                IssueDate = row.IssueDate,
                ExpiryDate = row.ExpiryDate,
                Location = row.Location,
                Notes = row.Notes,
            })
            .ToList();
        errors.AddRange(documents.SelectMany(
            document => DocumentService.Validate(document)
                .Select(error => $"Document '{document.Name}', {error.Field}: {error.Message}")));
        return documents;
    }

    private static List<StudyActivity> CreateStudyActivities(SeedFile seed, List<string> errors)
    {
        var names = seed.StudyActivities.Select(name => name.Trim()).ToList();
        ValidateNames(names, "study activity", errors);
        return names.Select((name, index) => new StudyActivity { Name = name, SortOrder = index + 1 }).ToList();
    }

    private static void ValidateNames(List<string> names, string kind, List<string> errors)
    {
        if (names.Any(name => name.Length == 0))
        {
            errors.Add($"A {kind} has no name.");
        }

        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
        {
            errors.Add($"Each {kind} name must be unique.");
        }
    }

    private static List<(ExpenseInput Input, RelocationTask? Task)> ReadExpenses(
        SeedFile seed,
        List<Category> categories,
        List<RelocationTask> tasks,
        DateOnly today,
        List<string> errors)
    {
        var expenses = new List<(ExpenseInput, RelocationTask?)>();

        foreach (var row in seed.Expenses)
        {
            var category = FindCategory(categories, row.Category);
            if (category is null)
            {
                errors.Add($"Expense '{row.Description}': unknown category '{row.Category}'.");
                continue;
            }

            var task = tasks.Find(candidate => candidate.Title == row.Task?.Trim());
            if (row.Task is not null && task is null)
            {
                errors.Add($"Expense '{row.Description}': unknown task '{row.Task}'.");
            }

            var input = new ExpenseInput
            {
                Date = row.Date,
                Description = row.Description,
                CategoryId = category.Id,
                Bucket = row.Bucket,
                Status = row.Status,
                Currency = row.Currency,
                PlannedAmount = row.PlannedAmount,
                ActualAmount = row.ActualAmount,
                PaymentMethod = row.PaymentMethod,
                Notes = row.Notes,
            };

            errors.AddRange(
                ExpenseService.Validate(input, today)
                    .Select(error => $"Expense '{row.Description}', {error.Field}: {error.Message}"));
            expenses.Add((input, task));
        }

        return expenses;
    }

    private static List<MonthlyBudgetInput> ReadMonthlyBudgets(
        SeedFile seed,
        List<Category> categories,
        List<string> errors)
    {
        var budgets = new List<MonthlyBudgetInput>();

        foreach (var row in seed.MonthlyBudgets)
        {
            var category = FindCategory(categories, row.Category);
            if (category is null)
            {
                errors.Add($"Monthly budget: unknown category '{row.Category}'.");
                continue;
            }

            var input = new MonthlyBudgetInput
            {
                CategoryId = category.Id,
                Month = row.Month,
                Currency = row.Currency,
                Amount = row.Amount,
                Reason = row.Reason,
            };

            errors.AddRange(
                BudgetService.Validate(input)
                    .Select(error => $"Monthly budget '{row.Category}', {error.Field}: {error.Message}"));
            if (budgets.Any(other => other.CategoryId == input.CategoryId && other.Month == input.Month))
            {
                errors.Add($"Monthly budget '{row.Category}': only one amount per month is allowed.");
            }

            budgets.Add(input);
        }

        return budgets;
    }

    private static Category? FindCategory(List<Category> categories, string name) =>
        categories.Find(category => string.Equals(category.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    private List<RelocationTask> CreateTasks(SeedFile seed, List<TaskSection> sections, List<string> errors)
    {
        var now = timeProvider.GetUtcNow();
        var tasks = new List<RelocationTask>();

        foreach (var row in seed.Tasks)
        {
            var section = sections.Find(
                candidate => string.Equals(candidate.Name, row.Section.Trim(), StringComparison.OrdinalIgnoreCase));
            if (section is null)
            {
                errors.Add($"Task '{row.Title}': unknown section '{row.Section}'.");
                continue;
            }

            var task = new RelocationTask
            {
                Title = row.Title.Trim(),
                SectionId = section.Id,
                Phase = row.Phase,
                Status = row.Status,
                Priority = row.Priority,
                DueDate = row.DueDate,
                Notes = row.Notes,
                Link = row.Link,
                CreatedAt = now,
                CompletedAt = row.Status == RelocationTaskStatus.Done ? now : null,
            };

            errors.AddRange(TaskService.Validate(task).Select(error => $"Task '{row.Title}': {error.Message}"));
            tasks.Add(task);
        }

        return tasks;
    }

    private sealed class SeedFile
    {
        public List<string> TaskSections { get; init; } = [];

        public List<SeedTask> Tasks { get; init; } = [];

        public List<SeedCategory> Categories { get; init; } = [];

        public List<SeedExpense> Expenses { get; init; } = [];

        public List<SeedMonthlyBudget> MonthlyBudgets { get; init; } = [];

        public List<SeedAccount> Accounts { get; init; } = [];

        public SeedSavingsGoal? SavingsGoal { get; init; }

        public List<SeedDocument> Documents { get; init; } = [];

        public List<string> StudyActivities { get; init; } = [];
    }

    private sealed class SeedDocument
    {
        public string Name { get; init; } = "";

        public required DocumentCategory Category { get; init; }

        public DocumentStatus Status { get; init; } = DocumentStatus.Needed;

        public DateOnly? IssueDate { get; init; }

        public DateOnly? ExpiryDate { get; init; }

        public string? Location { get; init; }

        public string? Notes { get; init; }
    }

    private sealed class SeedAccount
    {
        public string Name { get; init; } = "";

        public required Currency Currency { get; init; }

        public AccountType Type { get; init; } = AccountType.Cash;
    }

    private sealed class SeedSavingsGoal
    {
        public string Name { get; init; } = "";

        public required Currency Currency { get; init; }

        public required decimal Target { get; init; }

        public required DateOnly TargetDate { get; init; }
    }

    private sealed class SeedMonthlyBudget
    {
        public string Category { get; init; } = "";

        // The first day of the month.
        public required DateOnly Month { get; init; }

        public required Currency Currency { get; init; }

        public required decimal Amount { get; init; }

        public string? Reason { get; init; }
    }

    private sealed class SeedCategory
    {
        public string Name { get; init; } = "";

        public bool CountsTowardDaily { get; init; }
    }

    private sealed class SeedExpense
    {
        public string Description { get; init; } = "";

        public required DateOnly Date { get; init; }

        public string Category { get; init; } = "";

        public ExpenseBucket Bucket { get; init; } = ExpenseBucket.Relocation;

        public ExpenseStatus Status { get; init; } = ExpenseStatus.Planned;

        public required Currency Currency { get; init; }

        public decimal? PlannedAmount { get; init; }

        public decimal? ActualAmount { get; init; }

        public PaymentMethod? PaymentMethod { get; init; }

        public string? Notes { get; init; }

        // The title of the task to link.
        public string? Task { get; init; }
    }

    private sealed class SeedTask
    {
        public string Title { get; init; } = "";

        public string Section { get; init; } = "";

        public TaskPhase Phase { get; init; } = TaskPhase.PreDeparture;

        public RelocationTaskStatus Status { get; init; } = RelocationTaskStatus.Todo;

        public TaskPriority Priority { get; init; } = TaskPriority.Medium;

        public DateOnly? DueDate { get; init; }

        public string? Notes { get; init; }

        public string? Link { get; init; }
    }
}
