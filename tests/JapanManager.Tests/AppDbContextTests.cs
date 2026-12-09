namespace JapanManager.Tests;

public class AppDbContextTests
{
    [Fact]
    public async Task CreateDbContext_InMemorySqlite_CanConnect()
    {
        using var database = new TestDatabase();
        await using var context = database.CreateDbContext();

        Assert.True(await context.Database.CanConnectAsync(CancellationToken.None));
    }
}
