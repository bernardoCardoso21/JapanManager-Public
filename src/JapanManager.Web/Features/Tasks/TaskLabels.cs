namespace JapanManager.Web.Features.Tasks;

public static class TaskLabels
{
    public static string Label(this TaskPhase phase) => phase switch
    {
        TaskPhase.PreDeparture => "1. Pre-departure (Portugal)",
        TaskPhase.TravelAndArrival => "2. Travel & arrival",
        TaskPhase.FirstWeeks => "3. First weeks in Japan",
        TaskPhase.Settled => "4. Settled (Year 1)",
        TaskPhase.YearTwoAndBeyond => "5. Year 2 and beyond",
        _ => throw new ArgumentOutOfRangeException(nameof(phase), phase, null),
    };
}
