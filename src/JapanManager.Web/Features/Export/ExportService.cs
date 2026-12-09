using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using JapanManager.Web.Data;
using JapanManager.Web.Features.Budget;
using JapanManager.Web.Features.Documents;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Features.Savings;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Features.Study;
using JapanManager.Web.Features.Tasks;
using JapanManager.Web.Features.WorkHours;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.Export;

public sealed record ExportFile(string FileName, string ContentType, byte[] Content);

public class ExportService(
    IDbContextFactory<AppDbContext> contextFactory,
    UserClock userClock,
    TimeProvider timeProvider)
{
    private const int FormatVersion = 1;

    private static readonly IReadOnlyList<ExportTable> Tables =
    [
        Table<AppSettings>("Settings"),
        Table<TaskSection>("TaskSections"),
        Table<RelocationTask>("Tasks"),
        Table<ExchangeRate>("ExchangeRates"),
        Table<Category>("Categories"),
        Table<Expense>("Expenses"),
        Table<RecurringRule>("RecurringRules"),
        Table<RelocationFund>("RelocationFunds"),
        Table<MonthlyBudget>("MonthlyBudgets"),
        Table<MonthlyBudgetChange>("MonthlyBudgetChanges"),
        Table<Account>("Accounts"),
        Table<BalanceSnapshot>("BalanceSnapshots"),
        Table<SavingsGoal>("SavingsGoals"),
        Table<Document>("Documents"),
        Table<StudyActivity>("StudyActivities"),
        Table<StudyLog>("StudyLogs"),
        Table<Job>("Jobs"),
        Table<Shift>("Shifts"),
        Table<BreakPeriod>("BreakPeriods"),
    ];

    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    private static readonly string[] CsvHeader =
    [
        "Date", "Description", "Category", "Bucket", "Status", "Currency", "Planned amount", "Actual amount",
        "Variance", "Rate EUR/JPY", "Actual amount EUR", "Actual amount JPY", "Payment method", "Notes",
    ];

    public static IReadOnlyList<Type> ExportedTypes { get; } = [.. Tables.Select(table => table.EntityType)];

    public async Task<ExportFile> ExportJsonAsync(CancellationToken cancellationToken)
    {
        var today = await userClock.GetTodayAsync(cancellationToken);
        var exportedAt = timeProvider.GetUtcNow().UtcDateTime;

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var tables = new Dictionary<string, IReadOnlyList<object>>();
        foreach (var table in Tables)
        {
            tables[table.Name] = await table.ReadAsync(context, cancellationToken);
        }

        var content = JsonSerializer.SerializeToUtf8Bytes(
            new { formatVersion = FormatVersion, exportedAtUtc = exportedAt, tables },
            JsonOptions);
        return new ExportFile(
            $"japanmanager-{today:yyyy-MM-dd}.json",
            "application/json",
            content);
    }

    public async Task<ExportFile> ExportExpensesCsvAsync(
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken)
    {
        var today = await userClock.GetTodayAsync(cancellationToken);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var categoryNames = await context.Categories.AsNoTracking()
            .ToDictionaryAsync(category => category.Id, category => category.Name, cancellationToken);
        var expenses = await context.Expenses.AsNoTracking()
            .Where(expense => expense.Status != ExpenseStatus.Skipped)
            .Where(expense => from == null || expense.Date >= from)
            .Where(expense => to == null || expense.Date <= to)
            .ToListAsync(cancellationToken);

        var csv = new StringBuilder().Append(CsvWriter.Row(CsvHeader));
        foreach (var expense in expenses
                     .OrderBy(expense => expense.Date)
                     .ThenBy(expense => expense.Description, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(expense => expense.CreatedAt))
        {
            csv.Append(CsvWriter.Row(ToCsvFields(expense, categoryNames[expense.CategoryId])));
        }

        var content = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        return new ExportFile($"japanmanager-expenses-{today:yyyy-MM-dd}.csv", "text/csv", content);
    }

    private static string[] ToCsvFields(Expense expense, string categoryName)
    {
        var currency = expense.Amount.Currency;
        var actualEur = ConvertedActual(expense, Currency.EUR);
        var actualJpy = ConvertedActual(expense, Currency.JPY);

        return
        [
            expense.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            CsvWriter.Text(expense.Description),
            CsvWriter.Text(categoryName),
            expense.Bucket.ToString(),
            expense.Status.ToString(),
            currency.ToString(),
            FormatAmount(expense.Planned),
            FormatAmount(expense.Actual),
            FormatAmount(expense.Variance),
            expense.RateEurJpy?.ToString("0.########", CultureInfo.InvariantCulture) ?? "",
            FormatAmount(actualEur),
            FormatAmount(actualJpy),
            expense.PaymentMethod?.ToString() ?? "",
            CsvWriter.Text(expense.Notes),
        ];
    }

    private static Money? ConvertedActual(Expense expense, Currency target) =>
        expense.Actual is { } actual && expense.RateEurJpy is { } rate ? actual.ConvertTo(target, rate) : null;

    private static string FormatAmount(Money? money) =>
        money is null
            ? ""
            : money.Amount.ToString(money.Currency == Currency.JPY ? "0" : "0.00", CultureInfo.InvariantCulture);

    private static ExportTable Table<T>(string name) where T : class =>
        new(name, typeof(T), async (context, cancellationToken) =>
            [.. await context.Set<T>().AsNoTracking().ToListAsync(cancellationToken)]);

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var entityTypes = Tables.Select(table => table.EntityType).ToHashSet();
        return new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Converters = { new JsonStringEnumConverter() },
            TypeInfoResolver = new DefaultJsonTypeInfoResolver
            {
                Modifiers =
                {
                    typeInfo =>
                    {
                        if (!entityTypes.Contains(typeInfo.Type))
                        {
                            return;
                        }

                        // Computed properties and navigation properties aren't stored data.
                        for (var i = typeInfo.Properties.Count - 1; i >= 0; i--)
                        {
                            var property = typeInfo.Properties[i];
                            if (property.Set is null || entityTypes.Contains(property.PropertyType))
                            {
                                typeInfo.Properties.RemoveAt(i);
                            }
                        }
                    },
                },
            },
        };
    }

    private sealed record ExportTable(
        string Name,
        Type EntityType,
        Func<AppDbContext, CancellationToken, Task<IReadOnlyList<object>>> ReadAsync);
}
