using JapanManager.Web.Features.Study;

namespace JapanManager.Tests;

public sealed class StudyActivityServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly StudyActivityService _service;

    public StudyActivityServiceTests() => _service = new StudyActivityService(_database);

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task AddAsync_NewNames_AppendsInOrder()
    {
        await _service.AddAsync("Textbook", CancellationToken.None);
        await _service.AddAsync("  Anki  ", CancellationToken.None);

        var names = (await _service.GetAllAsync(CancellationToken.None)).Select(activity => activity.Name);

        Assert.Equal(["Textbook", "Anki"], names);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AddAsync_BlankName_IsRejected(string name)
    {
        var errors = await _service.AddAsync(name, CancellationToken.None);

        Assert.Equal(nameof(StudyActivity.Name), Assert.Single(errors).Field);
    }

    [Fact]
    public async Task AddAsync_DuplicateNameIgnoringCase_IsRejected()
    {
        await _service.AddAsync("Anki", CancellationToken.None);

        var errors = await _service.AddAsync("anki", CancellationToken.None);

        Assert.Single(errors);
        Assert.Single(await _service.GetAllAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AddAsync_JapaneseName_IsAccepted()
    {
        var errors = await _service.AddAsync("読解 (dokkai)", CancellationToken.None);

        Assert.Empty(errors);
    }

    [Fact]
    public async Task RenameAsync_ToAnotherActivitysName_IsRejected()
    {
        await _service.AddAsync("Anki", CancellationToken.None);
        await _service.AddAsync("Textbook", CancellationToken.None);
        var textbook = (await _service.GetAllAsync(CancellationToken.None))[1];

        var errors = await _service.RenameAsync(textbook.Id, "ANKI", CancellationToken.None);

        Assert.Single(errors);
    }

    [Fact]
    public async Task RenameAsync_ToItsOwnNameInOtherCase_IsAccepted()
    {
        await _service.AddAsync("anki", CancellationToken.None);
        var anki = Assert.Single(await _service.GetAllAsync(CancellationToken.None));

        var errors = await _service.RenameAsync(anki.Id, "Anki", CancellationToken.None);

        Assert.Empty(errors);
        Assert.Equal("Anki", Assert.Single(await _service.GetAllAsync(CancellationToken.None)).Name);
    }

    [Fact]
    public async Task MoveAsync_Down_SwapsWithTheNext()
    {
        await _service.AddAsync("A", CancellationToken.None);
        await _service.AddAsync("B", CancellationToken.None);
        var first = (await _service.GetAllAsync(CancellationToken.None))[0];

        await _service.MoveAsync(first.Id, 1, CancellationToken.None);

        var names = (await _service.GetAllAsync(CancellationToken.None)).Select(activity => activity.Name);
        Assert.Equal(["B", "A"], names);
    }

    [Fact]
    public async Task DeleteAsync_UnusedActivity_RemovesIt()
    {
        await _service.AddAsync("Anki", CancellationToken.None);
        var anki = Assert.Single(await _service.GetAllAsync(CancellationToken.None));

        var errors = await _service.DeleteAsync(anki.Id, CancellationToken.None);

        Assert.Empty(errors);
        Assert.Empty(await _service.GetAllAsync(CancellationToken.None));
    }

    [Fact]
    public async Task DeleteAsync_ActivityWithLogs_IsRejectedAndKept()
    {
        await _service.AddAsync("Anki", CancellationToken.None);
        var anki = Assert.Single(await _service.GetAllAsync(CancellationToken.None));
        await using (var context = _database.CreateDbContext())
        {
            context.StudyLogs.Add(new StudyLog { Date = new DateOnly(2026, 12, 9), Minutes = 10, ActivityId = anki.Id });
            await context.SaveChangesAsync();
        }

        var errors = await _service.DeleteAsync(anki.Id, CancellationToken.None);

        Assert.Single(errors);
        Assert.Single(await _service.GetAllAsync(CancellationToken.None));
    }
}
