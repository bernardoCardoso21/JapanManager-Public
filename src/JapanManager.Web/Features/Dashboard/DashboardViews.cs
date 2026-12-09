using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Dashboard;

public enum DeadlineKind
{
    Task,
    Expense,
    Document,
}

// Only expenses have an amount, and only documents are marked as urgent.
public sealed record Deadline(
    string Title,
    DateOnly Date,
    bool IsOverdue,
    DeadlineKind Kind,
    Money? Amount = null,
    bool IsUrgent = false);

public enum CountdownTarget
{
    Departure,
    ClassStart,
}

public sealed record CountdownStep(CountdownTarget Target, int Days);

// Next is null if no date is set or all of them have passed.
public sealed record Countdown(bool HasDates, CountdownStep? Next)
{
    public static Countdown For(DateOnly today, DateOnly? departure, DateOnly? classStart)
    {
        var next = StepTo(CountdownTarget.Departure, departure, today)
            ?? StepTo(CountdownTarget.ClassStart, classStart, today);
        return new Countdown(departure is not null || classStart is not null, next);
    }

    private static CountdownStep? StepTo(CountdownTarget target, DateOnly? date, DateOnly today) =>
        date is { } value && value >= today ? new CountdownStep(target, value.DayNumber - today.DayNumber) : null;
}
