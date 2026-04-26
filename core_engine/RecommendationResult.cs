public sealed record ScoredTaskItem(TaskItem Task, double Score);

public sealed record RecommendationResult(
    TaskItem? RecommendedTask,
    double Score,
    string Explanation,
    bool HighPressure,
    IReadOnlyList<ScoredTaskItem> AvailableTasks);
