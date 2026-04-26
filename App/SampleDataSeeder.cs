public static class SampleDataSeeder
{
    public static void SeedIfEmpty(TaskRepository repository)
    {
        var all = repository.LoadSnapshot();
        if (all.Tasks.Count > 0)
        {
            return;
        }

        var now = DateTime.UtcNow;

        var t1 = repository.AddTask(new TaskInput(
            Title: "Prepare investor deck",
            TaskType: "DeepWork",
            EstimatedDurationMinutes: 120,
            DeadlineUtc: now.AddHours(8),
            Urgency: 8,
            Importance: 9,
            LastWorkedOnUtc: now.AddDays(-1)));

        var t2 = repository.AddTask(new TaskInput(
            Title: "Collect Q1 metrics",
            TaskType: "Analysis",
            EstimatedDurationMinutes: 90,
            DeadlineUtc: now.AddHours(4),
            Urgency: 9,
            Importance: 7,
            LastWorkedOnUtc: now.AddDays(-3)));

        var t3 = repository.AddTask(new TaskInput(
            Title: "Draft launch email",
            TaskType: "Writing",
            EstimatedDurationMinutes: 45,
            DeadlineUtc: now.AddHours(6),
            Urgency: 7,
            Importance: 8,
            LastWorkedOnUtc: now.AddDays(-2)));

        var t4 = repository.AddTask(new TaskInput(
            Title: "Send launch email",
            TaskType: "Execution",
            EstimatedDurationMinutes: 15,
            DeadlineUtc: now.AddHours(10),
            Urgency: 6,
            Importance: 8,
            LastWorkedOnUtc: null));

        repository.AddDependency(taskId: t1, dependsOnTaskId: t2);
        repository.AddDependency(taskId: t4, dependsOnTaskId: t3);

        repository.RecordActualDuration(taskType: "Analysis", estimatedMinutes: 30, actualMinutes: 60);
        repository.RecordActualDuration(taskType: "Analysis", estimatedMinutes: 35, actualMinutes: 65);
    }
}
