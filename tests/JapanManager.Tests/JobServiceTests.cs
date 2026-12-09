using JapanManager.Web.Features.WorkHours;
using JapanManager.Web.Services;

namespace JapanManager.Tests;

public sealed class JobServiceTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly JobService _service;

    public JobServiceTests() => _service = new JobService(_database);

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task SaveAsync_NewJob_AddsActiveJobWithYenRate()
    {
        var errors = await _service.SaveAsync(null, new JobInput { Name = " Konbini ", HourlyRate = 1_100m }, CancellationToken.None);

        Assert.Empty(errors);
        var job = Assert.Single(await _service.GetAllAsync(CancellationToken.None));
        Assert.Equal("Konbini", job.Name);
        Assert.Equal(new Money(1_100m, Currency.JPY), job.HourlyRate);
        Assert.True(job.Active);
    }

    [Fact]
    public async Task SaveAsync_ExistingJob_UpdatesRateAndActive()
    {
        await _service.SaveAsync(null, new JobInput { Name = "Konbini", HourlyRate = 1_100m }, CancellationToken.None);
        var id = (await _service.GetAllAsync(CancellationToken.None))[0].Id;

        var errors = await _service.SaveAsync(
            id,
            new JobInput { Name = "Konbini", HourlyRate = 1_200m, Active = false },
            CancellationToken.None);

        Assert.Empty(errors);
        var job = Assert.Single(await _service.GetAllAsync(CancellationToken.None));
        Assert.Equal(new Money(1_200m, Currency.JPY), job.HourlyRate);
        Assert.False(job.Active);
    }

    [Fact]
    public async Task SaveAsync_EditOfDeletedJob_ReturnsErrorAndDoesNotRecreate()
    {
        await _service.SaveAsync(null, new JobInput { Name = "Konbini", HourlyRate = 1_100m }, CancellationToken.None);
        var id = (await _service.GetAllAsync(CancellationToken.None))[0].Id;
        await _service.DeleteAsync(id, CancellationToken.None);

        var errors = await _service.SaveAsync(
            id,
            new JobInput { Name = "Konbini", HourlyRate = 1_200m },
            CancellationToken.None);

        Assert.Contains(errors, error => error.Field == nameof(Job.Id));
        Assert.Empty(await _service.GetAllAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("", 1_000)]
    [InlineData("  ", 1_000)]
    public async Task SaveAsync_EmptyName_ReturnsError(string name, int rate)
    {
        var errors = await _service.SaveAsync(null, new JobInput { Name = name, HourlyRate = rate }, CancellationToken.None);

        Assert.Contains(errors, error => error.Field == nameof(JobInput.Name));
    }

    [Fact]
    public async Task SaveAsync_DuplicateNameInOtherCase_ReturnsError()
    {
        await _service.SaveAsync(null, new JobInput { Name = "Konbini", HourlyRate = 1_000m }, CancellationToken.None);

        var errors = await _service.SaveAsync(null, new JobInput { Name = "konbini", HourlyRate = 1_000m }, CancellationToken.None);

        Assert.Contains(errors, error => error.Field == nameof(JobInput.Name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1000.5")]
    public async Task SaveAsync_InvalidRate_ReturnsError(string? rate)
    {
        var input = new JobInput { Name = "Konbini", HourlyRate = rate is null ? null : decimal.Parse(rate) };

        var errors = await _service.SaveAsync(null, input, CancellationToken.None);

        Assert.Contains(errors, error => error.Field == nameof(JobInput.HourlyRate));
    }

    [Fact]
    public async Task DeleteAsync_JobWithShifts_ReturnsErrorAndKeepsJob()
    {
        await _service.SaveAsync(null, new JobInput { Name = "Konbini", HourlyRate = 1_000m }, CancellationToken.None);
        var job = (await _service.GetAllAsync(CancellationToken.None))[0];
        await using (var context = _database.CreateDbContext())
        {
            context.Shifts.Add(new Shift
            {
                JobId = job.Id,
                Date = new DateOnly(2027, 4, 12),
                StartTime = new TimeOnly(9, 0),
                EndTime = new TimeOnly(13, 0),
                HourlyRate = job.HourlyRate,
            });
            await context.SaveChangesAsync();
        }

        var errors = await _service.DeleteAsync(job.Id, CancellationToken.None);

        Assert.NotEmpty(errors);
        Assert.Single(await _service.GetAllAsync(CancellationToken.None));
    }

    [Fact]
    public async Task DeleteAsync_JobWithoutShifts_RemovesIt()
    {
        await _service.SaveAsync(null, new JobInput { Name = "Konbini", HourlyRate = 1_000m }, CancellationToken.None);
        var id = (await _service.GetAllAsync(CancellationToken.None))[0].Id;

        var errors = await _service.DeleteAsync(id, CancellationToken.None);

        Assert.Empty(errors);
        Assert.Empty(await _service.GetAllAsync(CancellationToken.None));
    }
}
