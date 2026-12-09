namespace JapanManager.Web.Features.Tasks;

public enum TaskPhase
{
    PreDeparture,
    TravelAndArrival,
    FirstWeeks,
    Settled,
    YearTwoAndBeyond,
}

public enum RelocationTaskStatus
{
    Todo,
    Doing,
    Waiting,
    Done,
}

public enum TaskPriority
{
    High,
    Medium,
    Low,
}
