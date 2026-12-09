using System.Globalization;
using System.Text;
using System.Text.Json;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Features.Study;
using JapanManager.Web.Features.WorkHours;
using JapanManager.Web.Features.Export;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Tests;

public sealed class ExportServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();
    private readonly ExportService _service;
    private readonly Guid _categoryId = Guid.CreateVersion7();

    public ExportServiceTests()
    {
        var timeProvider = new FixedTimeProvider(Now);
        _service = new ExportService(
            _database,
            new UserClock(timeProvider, new SettingsService(_database)),
            timeProvider);
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public void ExportedTypes_ComparedWithModel_ContainsEveryEntityTypeExceptLogin()
    {
        using var context = _database.CreateDbContext();
        var modelTypes = context.Model.GetEntityTypes()
            .Select(type => type.ClrType)
            .Where(type => type.Namespace != "Microsoft.AspNetCore.Identity")
            .ToHashSet();

        Assert.Equal(modelTypes, ExportService.ExportedTypes.ToHashSet());
    }

    [Fact]
    public async Task ExportJson_EmptyDatabase_ReturnsValidDocumentWithEveryTable()
    {
        var file = await _service.ExportJsonAsync(CancellationToken.None);

        using var document = JsonDocument.Parse(file.Content);
        var root = document.RootElement;
        Assert.Equal(1, root.GetProperty("formatVersion").GetInt32());
        Assert.Equal(Now.UtcDateTime, root.GetProperty("exportedAtUtc").GetDateTime().ToUniversalTime());
        Assert.Equal(ExportService.ExportedTypes.Count, root.GetProperty("tables").EnumerateObject().Count());
        Assert.Equal(0, root.GetProperty("tables").GetProperty("Expenses").GetArrayLength());
    }

    [Fact]
    public async Task ExportJson_ByDefault_ContainsNoLoginTables()
    {
        var file = await _service.ExportJsonAsync(CancellationToken.None);

        using var document = JsonDocument.Parse(file.Content);
        var names = document.RootElement.GetProperty("tables").EnumerateObject().Select(table => table.Name).ToList();
        Assert.DoesNotContain(names, name => name.StartsWith("AspNet", StringComparison.Ordinal));
        Assert.DoesNotContain(names, name => name.Contains("User", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExportJson_WithData_KeepsAmountsCurrenciesEnumNamesAndJapaneseText()
    {
        await SeedAsync(
            NewExpense("家賃 (rent)", new DateOnly(2027, 4, 1), ExpenseStatus.Paid,
                new Money(60000m, Currency.JPY), new Money(62000m, Currency.JPY), 180.5m));

        var file = await _service.ExportJsonAsync(CancellationToken.None);

        using var document = JsonDocument.Parse(file.Content);
        var expense = document.RootElement.GetProperty("tables").GetProperty("Expenses")[0];
        Assert.Equal("家賃 (rent)", expense.GetProperty("Description").GetString());
        Assert.Equal("Paid", expense.GetProperty("Status").GetString());
        Assert.Equal("Living", expense.GetProperty("Bucket").GetString());
        Assert.Equal("JPY", expense.GetProperty("Actual").GetProperty("Currency").GetString());
        Assert.Equal(62000m, expense.GetProperty("Actual").GetProperty("Amount").GetDecimal());
        Assert.Equal("2027-04-01", expense.GetProperty("Date").GetString());
        Assert.Equal(180.5m, expense.GetProperty("RateEurJpy").GetDecimal());
        Assert.Contains("家賃", Encoding.UTF8.GetString(file.Content));
    }

    [Fact]
    public async Task ExportJson_SkippedExpenseWithoutAmount_StillExports()
    {
        await SeedAsync(NewExpense("Generated", new DateOnly(2027, 1, 1), ExpenseStatus.Skipped, null, null, null));

        var file = await _service.ExportJsonAsync(CancellationToken.None);

        using var document = JsonDocument.Parse(file.Content);
        Assert.Equal(1, document.RootElement.GetProperty("tables").GetProperty("Expenses").GetArrayLength());
    }

    [Fact]
    public async Task ExportJson_ShiftAndStudyLog_OmitNavigationProperties()
    {
        var job = new Job { Name = "Konbini", HourlyRate = new Money(1100m, Currency.JPY) };
        var activity = new StudyActivity { Name = "Anki" };
        await using (var context = _database.CreateDbContext())
        {
            context.Jobs.Add(job);
            context.StudyActivities.Add(activity);
            context.Shifts.Add(new Shift
            {
                JobId = job.Id,
                Date = new DateOnly(2027, 5, 3),
                StartTime = new TimeOnly(9, 0),
                EndTime = new TimeOnly(13, 0),
            });
            context.StudyLogs.Add(new StudyLog { Date = new DateOnly(2027, 5, 3), Minutes = 30, ActivityId = activity.Id });
            await context.SaveChangesAsync();
        }

        var file = await _service.ExportJsonAsync(CancellationToken.None);

        using var document = JsonDocument.Parse(file.Content);
        var tables = document.RootElement.GetProperty("tables");
        Assert.False(tables.GetProperty("Shifts")[0].TryGetProperty("Job", out _));
        Assert.False(tables.GetProperty("StudyLogs")[0].TryGetProperty("Activity", out _));
    }

    [Fact]
    public async Task ExportJson_RowCounts_MatchDatabase()
    {
        await SeedAsync(
            NewExpense("A", new DateOnly(2027, 1, 1), ExpenseStatus.Planned, new Money(10m, Currency.EUR), null, null),
            NewExpense("B", new DateOnly(2027, 1, 2), ExpenseStatus.Planned, new Money(20m, Currency.EUR), null, null));

        var file = await _service.ExportJsonAsync(CancellationToken.None);

        using var document = JsonDocument.Parse(file.Content);
        var tables = document.RootElement.GetProperty("tables");
        Assert.Equal(2, tables.GetProperty("Expenses").GetArrayLength());
        Assert.Equal(1, tables.GetProperty("Categories").GetArrayLength());
    }

    [Theory]
    [InlineData("pt-PT")]
    [InlineData("ja-JP")]
    public async Task Export_UnderOtherCulture_MatchesInvariantOutput(string cultureName)
    {
        await SeedAsync(
            NewExpense("Lunch, \"set\"", new DateOnly(2027, 2, 3), ExpenseStatus.Paid,
                new Money(12.5m, Currency.EUR), new Money(13.75m, Currency.EUR), 161.25m));

        var (json, csv) = await ExportBothAsync(CultureInfo.InvariantCulture);
        var (otherJson, otherCsv) = await ExportBothAsync(CultureInfo.GetCultureInfo(cultureName));

        Assert.Equal(json, otherJson);
        Assert.Equal(csv, otherCsv);
    }

    [Fact]
    public async Task ExportJson_FileName_ContainsDateInUserTimeZone()
    {
        var file = await _service.ExportJsonAsync(CancellationToken.None);

        Assert.Equal("japanmanager-2026-12-08.json", file.FileName);
    }

    [Fact]
    public async Task ExportCsv_EmptyDatabase_ReturnsOnlyHeaderWithBom()
    {
        var file = await _service.ExportExpensesCsvAsync(null, null, CancellationToken.None);

        Assert.Equal([0xEF, 0xBB, 0xBF], file.Content.Take(3));
        Assert.Equal(
            "Date,Description,Category,Bucket,Status,Currency,Planned amount,Actual amount,Variance,"
            + "Rate EUR/JPY,Actual amount EUR,Actual amount JPY,Payment method,Notes\r\n",
            ReadCsv(file));
        Assert.Equal("japanmanager-expenses-2026-12-08.csv", file.FileName);
    }

    [Fact]
    public async Task ExportCsv_PaidExpense_WritesAmountsVarianceAndConversions()
    {
        await SeedAsync(
            NewExpense("家賃", new DateOnly(2027, 4, 1), ExpenseStatus.Paid,
                new Money(60000m, Currency.JPY), new Money(62000m, Currency.JPY), 200m, "note"));

        var lines = await CsvLinesAsync(null, null);

        Assert.Equal(
            "2027-04-01,家賃,Housing,Living,Paid,JPY,60000,62000,2000,200,310.00,62000,CardRevolut,note",
            lines[1]);
    }

    [Fact]
    public async Task ExportCsv_PlannedEuroExpense_LeavesActualAndConversionsEmpty()
    {
        await SeedAsync(
            NewExpense("Flight", new DateOnly(2027, 3, 1), ExpenseStatus.Planned,
                new Money(450.5m, Currency.EUR), null, null));

        var lines = await CsvLinesAsync(null, null);

        Assert.Equal("2027-03-01,Flight,Housing,Living,Planned,EUR,450.50,,,,,,,", lines[1]);
    }

    [Fact]
    public async Task ExportCsv_NegativeVariance_IsNotPrefixed()
    {
        await SeedAsync(
            NewExpense("Cheap", new DateOnly(2027, 3, 1), ExpenseStatus.Paid,
                new Money(100m, Currency.EUR), new Money(80.5m, Currency.EUR), 160m));

        var lines = await CsvLinesAsync(null, null);

        Assert.Contains(",100.00,80.50,-19.50,160,", lines[1]);
    }

    [Theory]
    [InlineData("=SUM(A1)", "'=SUM(A1)")]
    [InlineData("+1", "'+1")]
    [InlineData("-1", "'-1")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData("\tx", "'\tx")]
    [InlineData("safe", "safe")]
    public async Task ExportCsv_TextStartingWithFormulaCharacter_IsPrefixedWithApostrophe(string description, string expected)
    {
        await SeedAsync(NewExpense(description, new DateOnly(2027, 3, 1), ExpenseStatus.Planned,
            new Money(1m, Currency.EUR), null, null));

        var lines = await CsvLinesAsync(null, null);

        Assert.Equal($"2027-03-01,{expected},Housing", lines[1][..(11 + expected.Length + 8)]);
    }

    [Fact]
    public async Task ExportCsv_FieldsWithCommasQuotesAndLineBreaks_AreQuoted()
    {
        await SeedAsync(NewExpense("a,b \"c\"", new DateOnly(2027, 3, 1), ExpenseStatus.Planned,
            new Money(1m, Currency.EUR), null, null, "line1\nline2"));

        var text = ReadCsv(await _service.ExportExpensesCsvAsync(null, null, CancellationToken.None));

        Assert.Contains("\"a,b \"\"c\"\"\"", text);
        Assert.EndsWith("\"line1\nline2\"\r\n", text);
    }

    [Fact]
    public async Task ExportCsv_DateRange_IsInclusiveAtBothEnds()
    {
        await SeedAsync(
            NewExpense("before", new DateOnly(2027, 1, 31), ExpenseStatus.Planned, new Money(1m, Currency.EUR), null, null),
            NewExpense("first", new DateOnly(2027, 2, 1), ExpenseStatus.Planned, new Money(1m, Currency.EUR), null, null),
            NewExpense("last", new DateOnly(2027, 2, 28), ExpenseStatus.Planned, new Money(1m, Currency.EUR), null, null),
            NewExpense("after", new DateOnly(2027, 3, 1), ExpenseStatus.Planned, new Money(1m, Currency.EUR), null, null));

        var lines = await CsvLinesAsync(new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28));

        Assert.Equal(["2027-02-01", "2027-02-28"], lines.Skip(1).Select(line => line[..10]));
    }

    [Fact]
    public async Task ExportCsv_SkippedEntries_AreExcluded()
    {
        await SeedAsync(
            NewExpense("kept", new DateOnly(2027, 2, 1), ExpenseStatus.Planned, new Money(1m, Currency.EUR), null, null),
            NewExpense("skipped", new DateOnly(2027, 2, 2), ExpenseStatus.Skipped, new Money(1m, Currency.EUR), null, null));

        var lines = await CsvLinesAsync(null, null);

        Assert.Equal(2, lines.Count);
    }

    private async Task<(string Json, string Csv)> ExportBothAsync(CultureInfo culture)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try
        {
            var json = await _service.ExportJsonAsync(CancellationToken.None);
            var csv = await _service.ExportExpensesCsvAsync(null, null, CancellationToken.None);
            return (Encoding.UTF8.GetString(json.Content), ReadCsv(csv));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private async Task<List<string>> CsvLinesAsync(DateOnly? from, DateOnly? to)
    {
        var file = await _service.ExportExpensesCsvAsync(from, to, CancellationToken.None);
        return ReadCsv(file).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    private static string ReadCsv(ExportFile file) => new UTF8Encoding(true).GetString(file.Content).TrimStart('﻿');

    private async Task SeedAsync(params Expense[] expenses)
    {
        await using var context = _database.CreateDbContext();
        context.Categories.Add(new Category { Id = _categoryId, Name = "Housing" });
        context.Expenses.AddRange(expenses);
        await context.SaveChangesAsync();
    }

    private Expense NewExpense(
        string description,
        DateOnly date,
        ExpenseStatus status,
        Money? planned,
        Money? actual,
        decimal? rate,
        string? notes = null) =>
        new()
        {
            Description = description,
            Date = date,
            CategoryId = _categoryId,
            Bucket = ExpenseBucket.Living,
            Status = status,
            Planned = planned,
            Actual = actual,
            RateEurJpy = rate,
            PaymentMethod = status == ExpenseStatus.Paid ? PaymentMethod.CardRevolut : null,
            Notes = notes,
            CreatedAt = Now,
        };
}
