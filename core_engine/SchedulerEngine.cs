public sealed class SchedulerEngine
{
    private readonly ScoreWeights _weights;

    public SchedulerEngine(ScoreWeights weights)
    {
        _weights = weights;
    }

    public RecommendationResult Recommend(SchedulerSnapshot snapshot, DateTime nowUtc)
    {
        var pending = snapshot.Tasks.Where(t => !t.IsCompleted).ToList();
        if (pending.Count == 0)
        {
            return new RecommendationResult(null, 0, "All tasks are completed.", false, Array.Empty<ScoredTaskItem>());
        }

        var pendingIds = pending.Select(t => t.Id).ToHashSet();
        var pendingDeps = snapshot.Dependencies
            .Where(d => pendingIds.Contains(d.TaskId) && pendingIds.Contains(d.DependsOnTaskId))
            .ToList();

        var availableIds = GraphAlgorithms.KahnAvailable(pending.Select(t => t.Id), pendingDeps);
        var available = pending.Where(t => availableIds.Contains(t.Id)).ToList();

        var outgoingCounts = GraphAlgorithms.OutgoingCounts(pending.Select(t => t.Id), pendingDeps);

        var statsByType = snapshot.TaskTypeStats.ToDictionary(s => s.TaskType, StringComparer.OrdinalIgnoreCase);

        var scoredAvailable = available
            .Select(t => ComputeScore(
                t,
                outgoingCounts.GetValueOrDefault(t.Id, 0),
                pending.Count,
                nowUtc,
                statsByType.GetValueOrDefault(t.TaskType)))
            .ToList();

        if (scoredAvailable.Count == 0)
        {
            return new RecommendationResult(null, 0, "Every pending task is currently blocked by dependencies.", false, Array.Empty<ScoredTaskItem>());
        }

        var heap = new BinaryMaxHeap<ScoredTask>(ScoredTaskComparer.Instance);
        foreach (var scoredTask in scoredAvailable)
        {
            heap.Push(scoredTask);
        }

        var top = heap.Pop();
        var pressure = IsHighPressure(available, nowUtc);
        var explanation = Explain(top, nowUtc);

        var availableTaskItems = scoredAvailable
            .OrderByDescending(st => st.TotalScore)
            .Select(st => new ScoredTaskItem(st.Task, st.TotalScore))
            .ToList();

        return new RecommendationResult(top.Task, top.TotalScore, explanation, pressure, availableTaskItems);
    }

    private ScoredTask ComputeScore(TaskItem task, int dependentsCount, int totalPending, DateTime nowUtc, TaskTypeStat? typeStat)
    {
        var urgencyN = UrgencyRule(task);
        var importanceN = ImportanceRule(task);

        var hoursRemaining = Math.Max((task.DeadlineUtc - nowUtc).TotalHours, 0.05);
        var hoursNeeded = Math.Max(task.AdjustedDurationMinutes / 60.0, 0.05);
        var criticalRatio = hoursRemaining / hoursNeeded;

        var graphRisk = GraphCriticalityRule(dependentsCount, totalPending);
        var dueRisk = DueRiskRule(criticalRatio, hoursRemaining * 60.0, typeStat);
        var risk = ComposedRisk(graphRisk, dueRisk);

        var inactivityStart = task.LastWorkedOnUtc ?? task.CreatedUtc;
        var daysStalled = Math.Max((nowUtc - inactivityStart).TotalDays, 0.0);
        var procrastinationPenalty = AgingRule(daysStalled);

        var criticalUrgency = ApparentTardinessCostRule(criticalRatio);

        var total = (_weights.Alpha * urgencyN)
                  + (_weights.Beta * importanceN)
                  + (_weights.Gamma * risk)
                  + (_weights.Delta * procrastinationPenalty)
                  + (_weights.Epsilon * criticalUrgency);

        return new ScoredTask(task, total, risk, procrastinationPenalty, criticalRatio, daysStalled);
    }

    // Sub-rules of the composite priority dispatching score (see docs/ALGORITHMS.md §7).
    // Each function maps task state to a sub-score in [0, 1].

    private static double UrgencyRule(TaskItem task)
        => Math.Clamp(task.Urgency / 10.0, 0.0, 1.0);

    private static double ImportanceRule(TaskItem task)
        => Math.Clamp(task.Importance / 10.0, 0.0, 1.0);

    private static double GraphCriticalityRule(int dependentsCount, int totalPending)
        => totalPending <= 1 ? 0.0 : (double)dependentsCount / (totalPending - 1);

    // Probabilistic due-risk: returns P(actual_duration > time_remaining)
    // under a log-normal distribution fitted to the task type's observed
    // (RawMean, RawM2) via Welford. When fewer than two samples are
    // available the distribution is undefined, so we fall back to the
    // closed-form Critical-Ratio heuristic (Goodman 1965).
    private static double DueRiskRule(double criticalRatio, double timeRemainingMinutes, TaskTypeStat? typeStat)
    {
        if (typeStat is { SampleCount: >= 2, RawMeanMinutes: > 0, RawM2Minutes: > 0 })
        {
            var variance = typeStat.RawM2Minutes / (typeStat.SampleCount - 1);
            return Math.Clamp(
                LogNormalRisk.ProbabilityExceeds(typeStat.RawMeanMinutes, variance, timeRemainingMinutes),
                0.0, 1.0);
        }

        return criticalRatio < 1.0 ? Math.Clamp(1.0 - criticalRatio, 0.0, 1.0) : 0.0;
    }

    private static double ComposedRisk(double graphRisk, double dueRisk)
        => Math.Clamp(0.65 * graphRisk + 0.35 * dueRisk, 0.0, 1.0);

    // Anti-starvation aging penalty (Silberschatz et al. 2018, ch. 6).
    private static double AgingRule(double daysStalled)
        => Math.Clamp(daysStalled / 7.0, 0.0, 1.0);

    // Apparent Tardiness Cost family (Vepsalainen & Morton 1987).
    private static double ApparentTardinessCostRule(double criticalRatio)
        => Math.Clamp((1.0 / criticalRatio) / 4.0, 0.0, 1.0);

    private static bool IsHighPressure(IReadOnlyList<TaskItem> available, DateTime nowUtc)
    {
        var ordered = available.OrderBy(t => t.DeadlineUtc).ToList();
        var cumulativeHours = 0.0;
        foreach (var task in ordered)
        {
            cumulativeHours += task.AdjustedDurationMinutes / 60.0;
            var hoursUntilDeadline = (task.DeadlineUtc - nowUtc).TotalHours;
            if (cumulativeHours - hoursUntilDeadline > 0.0001) return true;
        }
        return false;
    }

    private static string Explain(ScoredTask top, DateTime nowUtc)
    {
        var reasons = new List<string>();
        if (top.RiskScore >= 0.65) reasons.Add("This task is becoming a bottleneck for your other goals.");
        if (top.ProcrastinationPenalty >= 0.55) reasons.Add($"You've been putting this off for {Math.Round(top.DaysStalled)} days; it's time to clear it.");
        if (top.CriticalRatio <= 1.15) reasons.Add("Mathematical urgency: You have exactly enough time left to finish this if you start now.");
        var timeLeft = top.Task.DeadlineUtc - nowUtc;
        if (reasons.Count == 0) reasons.Add($"This is your top priority because it's due in about {Math.Max(1, (int)Math.Ceiling(timeLeft.TotalHours))} hours.");
        return string.Join(" ", reasons);
    }

    private sealed record ScoredTask(TaskItem Task, double TotalScore, double RiskScore, double ProcrastinationPenalty, double CriticalRatio, double DaysStalled);

    private sealed class ScoredTaskComparer : IComparer<ScoredTask>
    {
        public static readonly ScoredTaskComparer Instance = new();
        public int Compare(ScoredTask? x, ScoredTask? y)
        {
            if (x is null || y is null) throw new InvalidOperationException("Cannot compare null scores.");
            var byScore = x.TotalScore.CompareTo(y.TotalScore);
            if (byScore != 0) return byScore;
            var byDeadline = y.Task.DeadlineUtc.CompareTo(x.Task.DeadlineUtc);
            if (byDeadline != 0) return byDeadline;
            var byImportance = x.Task.Importance.CompareTo(y.Task.Importance);
            if (byImportance != 0) return byImportance;
            return y.Task.Id.CompareTo(x.Task.Id);
        }
    }
}
