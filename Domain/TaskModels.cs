public sealed record TaskInput(
    string Title,
    string TaskType,
    int EstimatedDurationMinutes,
    DateTime DeadlineUtc,
    double Urgency,
    double Importance,
    DateTime? LastWorkedOnUtc);

public sealed record TaskItem(
    int Id,
    string Title,
    string TaskType,
    int EstimatedDurationMinutes,
    double AdjustedDurationMinutes,
    DateTime DeadlineUtc,
    double Urgency,
    double Importance,
    DateTime CreatedUtc,
    DateTime? LastWorkedOnUtc,
    bool IsCompleted);

public sealed record Dependency(int TaskId, int DependsOnTaskId);

// Per-TaskType statistical accumulator persisted in the TaskTypeStats table.
//
//   EwmaMinutes      — exponentially-weighted average of actual durations
//                      used for the AdjustedDurationMinutes of pending tasks
//                      of this type. (Holt 1957.)
//
//   RawMeanMinutes   — arithmetic mean of all observed actuals; the central
//                      estimate consumed by the log-normal risk model.
//                      (Welford 1962.)
//
//   RawM2Minutes     — Welford's running sum of squared deviations from
//                      RawMeanMinutes. SampleVariance = RawM2 / (n - 1)
//                      when n >= 2.
//
//   SampleCount      — number of (estimated, actual) observations folded in.
public sealed record TaskTypeStat(
    string TaskType,
    double EwmaMinutes,
    double RawMeanMinutes,
    double RawM2Minutes,
    int SampleCount);

public sealed record SchedulerSnapshot(
    IReadOnlyList<TaskItem> Tasks,
    IReadOnlyList<Dependency> Dependencies,
    IReadOnlyList<TaskTypeStat> TaskTypeStats);
