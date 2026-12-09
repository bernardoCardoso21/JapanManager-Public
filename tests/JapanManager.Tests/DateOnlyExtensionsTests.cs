using JapanManager.Web.Services;

namespace JapanManager.Tests;

public sealed class DateOnlyExtensionsTests
{
    [Theory]
    [InlineData("2026-12-07", "2026-12-07")]
    [InlineData("2026-12-09", "2026-12-07")]
    [InlineData("2026-12-13", "2026-12-07")]
    [InlineData("2026-12-14", "2026-12-14")]
    public void WeekStart_AnyDay_ReturnsTheMonday(string date, string expected)
    {
        Assert.Equal(DateOnly.Parse(expected), DateOnly.Parse(date).WeekStart());
    }
}
