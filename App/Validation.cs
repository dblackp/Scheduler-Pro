public static class InputValidator
{
    private const int TitleMaxLength = 200;
    private const int TaskTypeMaxLength = 50;
    private const int DurationMaxMinutes = 2880;
    private const double DeadlineSlackSeconds = 30;

    private static readonly HashSet<string> AllowedTaskTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Study", "Project", "Health", "Gym",
        "DeepWork", "Analysis", "Writing", "Execution", "Review", "Admin"
    };

    public static void ValidateTaskInput(TaskInputDto input)
    {
        ValidateTitle(input.Title);
        ValidateTaskType(input.TaskType);
        ValidateDuration(input.EstimatedDurationMinutes);
        ValidateUrgencyImportance(input.Urgency, input.Importance);

        var now = DateTime.UtcNow;
        if (input.DeadlineUtc < now.AddSeconds(-DeadlineSlackSeconds))
            throw new ArgumentException("Deadline cannot be in the past.");

        var minutesUntilDeadline = (input.DeadlineUtc - now).TotalMinutes;
        if (input.EstimatedDurationMinutes > minutesUntilDeadline)
            throw new ArgumentException(
                $"Task takes {input.EstimatedDurationMinutes}m but deadline is only {Math.Max(0, (int)minutesUntilDeadline)}m away.");
    }

    public static void ValidateTaskUpdate(UpdateTaskDto dto)
    {
        ValidateUrgencyImportance(dto.Urgency, dto.Importance);

        if (dto.EstimatedDurationMinutes.HasValue)
        {
            ValidateDuration(dto.EstimatedDurationMinutes.Value);

            var minutesUntilDeadline = (dto.DeadlineUtc - DateTime.UtcNow).TotalMinutes;
            if (dto.EstimatedDurationMinutes.Value > minutesUntilDeadline)
                throw new ArgumentException(
                    $"Task takes {dto.EstimatedDurationMinutes.Value}m but deadline is only {Math.Max(0, (int)minutesUntilDeadline)}m away.");
        }
    }

    public static void ValidateDependency(int taskId, int dependsOnId)
    {
        if (taskId <= 0)
            throw new ArgumentException("Task ID must be greater than 0.");

        if (dependsOnId <= 0)
            throw new ArgumentException("DependsOnTaskId must be greater than 0.");

        if (taskId == dependsOnId)
            throw new ArgumentException("A task cannot depend on itself.");
    }

    private static void ValidateTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Title cannot be empty.");

        if (title.Length > TitleMaxLength)
            throw new ArgumentException($"Title cannot exceed {TitleMaxLength} characters.");
    }

    private static void ValidateTaskType(string taskType)
    {
        if (string.IsNullOrWhiteSpace(taskType))
            throw new ArgumentException("Task type cannot be empty.");

        if (taskType.Length > TaskTypeMaxLength)
            throw new ArgumentException($"Task type cannot exceed {TaskTypeMaxLength} characters.");

        if (!AllowedTaskTypes.Contains(taskType))
            throw new ArgumentException(
                $"Task type '{taskType}' is not recognized. Allowed: {string.Join(", ", AllowedTaskTypes)}.");
    }

    private static void ValidateUrgencyImportance(double urgency, double importance)
    {
        if (double.IsNaN(urgency) || urgency < 0 || urgency > 10)
            throw new ArgumentException("Urgency must be between 0 and 10.");

        if (double.IsNaN(importance) || importance < 0 || importance > 10)
            throw new ArgumentException("Importance must be between 0 and 10.");
    }

    private static void ValidateDuration(int minutes)
    {
        if (minutes <= 0 || minutes > DurationMaxMinutes)
            throw new ArgumentException($"Duration must be between 1 and {DurationMaxMinutes} minutes (48 hours max).");
    }
}
