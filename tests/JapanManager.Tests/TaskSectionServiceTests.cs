using JapanManager.Web.Features.Tasks;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Tests;

public sealed class TaskSectionServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly TaskSectionService _service;

    public TaskSectionServiceTests() => _service = new TaskSectionService(_database);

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

        var errors = await _service.AddAsync(name, CancellationToken.None);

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
    public async Task RenameAsync_NameOfAnotherSection_IsRejected()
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
        var sections = await _service.GetAllAsync(CancellationToken.None);

        await _service.MoveAsync(sections[2].Id, -1, CancellationToken.None);

        Assert.Equal(["A", "C", "B"], await NamesAsync());
    }

    [Fact]
    public async Task MoveAsync_PastTheEnd_ChangesNothing()
    {
        await AddAsync("A", "B");
        var sections = await _service.GetAllAsync(CancellationToken.None);

        await _service.MoveAsync(sections[0].Id, -1, CancellationToken.None);
        await _service.MoveAsync(sections[1].Id, 1, CancellationToken.None);

        Assert.Equal(["A", "B"], await NamesAsync());
    }

    [Fact]
    public async Task DeleteAsync_EmptySection_RemovesIt()
    {
        await AddAsync("Visa");
        var id = (await _service.GetAllAsync(CancellationToken.None))[0].Id;

        Assert.Empty(await _service.DeleteAsync(id, CancellationToken.None));

        Assert.Empty(await NamesAsync());
    }

    [Fact]
    public async Task DeleteAsync_SectionWithTasks_IsRejected()
    {
        await AddAsync("Visa");
        var id = (await _service.GetAllAsync(CancellationToken.None))[0].Id;
        await using (var context = _database.CreateDbContext())
        {
            context.Tasks.Add(new RelocationTask { Title = "A", SectionId = id });
            await context.SaveChangesAsync();
        }

        Assert.Single(await _service.DeleteAsync(id, CancellationToken.None));

        Assert.Equal(["Visa"], await NamesAsync());
        await using var check = _database.CreateDbContext();
        Assert.Equal(1, await check.Tasks.CountAsync());
    }

    private async Task AddAsync(params string[] names)
    {
        foreach (var name in names)
        {
            Assert.Empty(await _service.AddAsync(name, CancellationToken.None));
        }
    }

    private async Task<IEnumerable<string>> NamesAsync() =>
        (await _service.GetAllAsync(CancellationToken.None)).Select(section => section.Name);
}
