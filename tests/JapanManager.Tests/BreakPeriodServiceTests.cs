using JapanManager.Web.Features.WorkHours;

namespace JapanManager.Tests;

public sealed class BreakPeriodServiceTests : IDisposable
{
    private static readonly DateOnly Start = new(2027, 7, 26);

    private readonly TestDatabase _database = new();
    private readonly BreakPeriodService _service;

    public BreakPeriodServiceTests() => _service = new BreakPeriodService(_database);

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task AddAsync_ValidPeriod_Adds()
    {
        var errors = await AddAsync("Summer break", Start, Start.AddDays(40));

        Assert.Empty(errors);
        var period = Assert.Single(await _service.GetAllAsync(CancellationToken.None));
        Assert.Equal("Summer break", period.Name);
    }

    [Fact]
    public async Task AddAsync_OneDay_Adds()
    {
        Assert.Empty(await AddAsync("Holiday", Start, Start));
    }

    [Fact]
    public async Task AddAsync_EndBeforeStart_ReturnsError()
    {
        var errors = await AddAsync("Summer break", Start, Start.AddDays(-1));

        Assert.Contains(errors, error => error.Field == nameof(BreakPeriodInput.EndDate));
    }

    [Fact]
    public async Task AddAsync_MissingNameAndDates_ReturnsErrors()
    {
        var errors = await _service.AddAsync(new BreakPeriodInput(), CancellationToken.None);

        Assert.Contains(errors, error => error.Field == nameof(BreakPeriodInput.Name));
        Assert.Contains(errors, error => error.Field == nameof(BreakPeriodInput.StartDate));
        Assert.Contains(errors, error => error.Field == nameof(BreakPeriodInput.EndDate));
    }

    [Fact]
    public async Task AddAsync_OverlapsExistingPeriod_ReturnsError()
    {
        await AddAsync("Summer break", Start, Start.AddDays(40));

        var errors = await AddAsync("Other", Start.AddDays(40), Start.AddDays(45));

        Assert.Contains(errors, error => error.Field == nameof(BreakPeriodInput.StartDate));
    }

    [Fact]
    public async Task AddAsync_AdjacentToExistingPeriod_Adds()
    {
        await AddAsync("Summer break", Start, Start.AddDays(40));

        Assert.Empty(await AddAsync("Extra week", Start.AddDays(41), Start.AddDays(47)));
    }

    [Fact]
    public async Task DeleteAsync_ExistingPeriod_RemovesIt()
    {
        await AddAsync("Summer break", Start, Start.AddDays(40));
        var id = (await _service.GetAllAsync(CancellationToken.None))[0].Id;

        await _service.DeleteAsync(id, CancellationToken.None);

        Assert.Empty(await _service.GetAllAsync(CancellationToken.None));
    }

    private Task<IReadOnlyList<Web.Services.ValidationError>> AddAsync(string name, DateOnly start, DateOnly end) =>
        _service.AddAsync(new BreakPeriodInput { Name = name, StartDate = start, EndDate = end }, CancellationToken.None);
}
