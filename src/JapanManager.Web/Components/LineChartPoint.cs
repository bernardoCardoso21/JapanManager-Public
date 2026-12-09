namespace JapanManager.Web.Components;

// Date places the point on the horizontal axis, and Name identifies it in full.
public sealed record LineChartPoint(DateOnly Date, string Name, decimal Value);
