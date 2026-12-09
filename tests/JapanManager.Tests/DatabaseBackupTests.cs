using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace JapanManager.Tests;

public sealed class DatabaseBackupTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2027, 2, 10, 23, 30, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();
    private readonly string _directory = Directory.CreateTempSubdirectory("japanmanager-backups-").FullName;
    private readonly DatabaseBackup _backup;

    public DatabaseBackupTests() =>
        _backup = new DatabaseBackup(
            _database,
            Options.Create(new BackupOptions { Path = _directory, Keep = 3 }),
            new FixedTimeProvider(Now));

    public void Dispose()
    {
        _database.Dispose();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task CreateAsync_WithData_BackupHasSameRowCounts()
    {
        await using (var context = _database.CreateDbContext())
        {
            context.Categories.AddRange(new Category { Name = "Food" }, new Category { Name = "Rent" });
            await context.SaveChangesAsync();
        }

        var path = await _backup.CreateAsync("copy.db", CancellationToken.None);

        await using var context2 = _database.CreateDbContext();
        var source = (SqliteConnection)context2.Database.GetDbConnection();
        await using var copy = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
        await copy.OpenAsync();
        var tables = await QueryAsync(source, "SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name");
        Assert.NotEmpty(tables);
        Assert.Equal(tables, await QueryAsync(copy, "SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name"));
        foreach (var table in tables)
        {
            var sql = $"SELECT COUNT(*) FROM \"{table}\"";
            Assert.Equal(await QueryAsync(source, sql), await QueryAsync(copy, sql));
        }

        Assert.Equal(["2"], await QueryAsync(copy, "SELECT COUNT(*) FROM Categories"));
    }

    [Fact]
    public async Task CreateDailyAsync_NoBackupToday_CreatesFileNamedByUtcDate()
    {
        var path = await _backup.CreateDailyAsync(CancellationToken.None);

        Assert.Equal(Path.Combine(_directory, "japanmanager-20270210.db"), path);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task CreateDailyAsync_AlreadyBackedUpToday_SkipsIt()
    {
        await _backup.CreateDailyAsync(CancellationToken.None);

        var path = await _backup.CreateDailyAsync(CancellationToken.None);

        Assert.Null(path);
        Assert.Single(Directory.GetFiles(_directory));
    }

    [Fact]
    public async Task CreateDailyAsync_PartialFileFromInterruptedBackup_ReplacesItWithCompleteBackup()
    {
        await File.WriteAllTextAsync(Path.Combine(_directory, "japanmanager-20270210.db.partial"), "partial");

        var path = await _backup.CreateDailyAsync(CancellationToken.None);

        Assert.Equal(["japanmanager-20270210.db"], new DirectoryInfo(_directory).GetFiles().Select(file => file.Name).ToArray());
        await using var copy = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
        Assert.NotEmpty(await QueryAsync(copy, "SELECT name FROM sqlite_master WHERE type = 'table'"));
    }

    [Fact]
    public async Task CreateDailyAsync_MoreThanKeep_DeletesOldestDailyBackupsOnly()
    {
        foreach (var name in new[] { "japanmanager-20270201.db", "japanmanager-20270205.db", "japanmanager-20270207.db", "pre-migrate-20270101-120000.db" })
        {
            await File.WriteAllTextAsync(Path.Combine(_directory, name), "old");
        }

        await _backup.CreateDailyAsync(CancellationToken.None);

        Assert.Equal(
            ["japanmanager-20270205.db", "japanmanager-20270207.db", "japanmanager-20270210.db", "pre-migrate-20270101-120000.db"],
            new DirectoryInfo(_directory).GetFiles().Select(file => file.Name).Order().ToArray());
    }

    private static async Task<List<string>> QueryAsync(SqliteConnection connection, string sql)
    {
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync();
        }

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync())
        {
            values.Add(Convert.ToString(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture) ?? "");
        }

        return values;
    }
}
