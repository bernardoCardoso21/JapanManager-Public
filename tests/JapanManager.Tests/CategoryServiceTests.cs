using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Tests;

public sealed class CategoryServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly CategoryService _service;

    public CategoryServiceTests() => _service = new CategoryService(_database);

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task AddAsync_NewNames_AppendsInOrder()
    {
        await AddAsync("  Visa  ", "Housing");

        Assert.Equal(["Visa", "Housing"], await NamesAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("visa")]
    public async Task AddAsync_BlankOrDuplicateName_IsRejected(string name)
    {
        await AddAsync("Visa");

        var errors = await _service.AddAsync(name, false, CancellationToken.None);

        Assert.Single(errors);
        Assert.Equal(["Visa"], await NamesAsync());
    }

    [Fact]
    public async Task RenameAsync_ChangingOnlyCase_IsAccepted()
    {
        await AddAsync("visa");
        var id = (await _service.GetAllAsync(CancellationToken.None))[0].Id;

        Assert.Empty(await _service.RenameAsync(id, "Visa", CancellationToken.None));

        Assert.Equal(["Visa"], await NamesAsync());
    }

    [Fact]
    public async Task RenameAsync_NameOfAnotherCategory_IsRejected()
    {
        await AddAsync("Visa", "Housing");
        var id = (await _service.GetAllAsync(CancellationToken.None))[1].Id;

        Assert.Single(await _service.RenameAsync(id, "VISA", CancellationToken.None));

        Assert.Equal(["Visa", "Housing"], await NamesAsync());
    }

    [Fact]
    public async Task MoveAsync_Up_SwapsWithPrevious()
    {
        await AddAsync("A", "B", "C");
        var categories = await _service.GetAllAsync(CancellationToken.None);

        await _service.MoveAsync(categories[2].Id, -1, CancellationToken.None);

        Assert.Equal(["A", "C", "B"], await NamesAsync());
    }

    [Fact]
    public async Task MoveAsync_PastTheEnd_ChangesNothing()
    {
        await AddAsync("A", "B");
        var categories = await _service.GetAllAsync(CancellationToken.None);

        await _service.MoveAsync(categories[0].Id, -1, CancellationToken.None);
        await _service.MoveAsync(categories[1].Id, 1, CancellationToken.None);

        Assert.Equal(["A", "B"], await NamesAsync());
    }

    [Fact]
    public async Task DeleteAsync_UnusedCategory_RemovesIt()
    {
        await AddAsync("Visa");
        var id = (await _service.GetAllAsync(CancellationToken.None))[0].Id;

        Assert.Empty(await _service.DeleteAsync(id, CancellationToken.None));

        Assert.Empty(await NamesAsync());
    }

    [Fact]
    public async Task DeleteAsync_CategoryInUse_IsRejected()
    {
        await AddAsync("Visa");
        var id = (await _service.GetAllAsync(CancellationToken.None))[0].Id;
        await using (var context = _database.CreateDbContext())
        {
            context.Expenses.Add(new Expense
            {
                Description = "A",
                CategoryId = id,
                Planned = new Money(1m, Currency.EUR),
            });
            await context.SaveChangesAsync();
        }

        Assert.Single(await _service.DeleteAsync(id, CancellationToken.None));

        Assert.Equal(["Visa"], await NamesAsync());
        await using var check = _database.CreateDbContext();
        Assert.Equal(1, await check.Expenses.CountAsync());
    }

    [Fact]
    public async Task DeleteAsync_CategoryUsedByRecurringRule_IsRejected()
    {
        await AddAsync("Housing");
        var id = (await _service.GetAllAsync(CancellationToken.None))[0].Id;
        await using (var context = _database.CreateDbContext())
        {
            context.RecurringRules.Add(new RecurringRule
            {
                Description = "Rent",
                Amount = new Money(60_000m, Currency.JPY),
                CategoryId = id,
                DayOfMonth = 1,
            });
            await context.SaveChangesAsync();
        }

        Assert.Single(await _service.DeleteAsync(id, CancellationToken.None));

        Assert.Equal(["Housing"], await NamesAsync());
    }

    [Fact]
    public async Task SetCountsTowardDailyAsync_Changed_IsSaved()
    {
        Assert.Empty(await _service.AddAsync("Food", true, CancellationToken.None));
        var food = Assert.Single(await _service.GetAllAsync(CancellationToken.None));
        Assert.True(food.CountsTowardDaily);

        await _service.SetCountsTowardDailyAsync(food.Id, false, CancellationToken.None);

        Assert.False(Assert.Single(await _service.GetAllAsync(CancellationToken.None)).CountsTowardDaily);
    }

    private async Task AddAsync(params string[] names)
    {
        foreach (var name in names)
        {
            Assert.Empty(await _service.AddAsync(name, false, CancellationToken.None));
        }
    }

    private async Task<IEnumerable<string>> NamesAsync() =>
        (await _service.GetAllAsync(CancellationToken.None)).Select(category => category.Name);
}
