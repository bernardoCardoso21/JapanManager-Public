namespace JapanManager.Web.Components;

// Name identifies the point in full, and Label is its short text on the axis, if it has one.
public sealed record ChartPoint(string Name, decimal Value, string? Label = null, bool IsHighlighted = false);
