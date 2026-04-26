const string connectionString = "Data Source=schedulerpro.db";

var repository = new TaskRepository(connectionString);
repository.Initialize();
SampleDataSeeder.SeedIfEmpty(repository);

// Score weights — see Engine/ScoreWeights.cs for documented rationale
var weights = ScoreWeights.CreateNormalized(alpha: 0.27, beta: 0.23, gamma: 0.20, delta: 0.15, epsilon: 0.15);
var engine = new SchedulerEngine(weights);

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(repository);
builder.Services.AddSingleton(engine);

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();

// GET /api/recommendation — returns top task + pressure signal
app.MapGet("/api/recommendation", (TaskRepository repo, SchedulerEngine eng) =>
{
    var snapshot = repo.LoadSnapshot();
    var result = eng.Recommend(snapshot, DateTime.UtcNow);
    return Results.Ok(result);
});

// GET /api/tasks — returns all tasks (completed + pending)
app.MapGet("/api/tasks", (TaskRepository repo) =>
{
    return Results.Ok(repo.GetAllTasks());
});

// POST /api/tasks — add a new task
app.MapPost("/api/tasks", (TaskInputDto dto, TaskRepository repo) =>
{
    try
    {
        InputValidator.ValidateTaskInput(dto);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new ApiError(ex.Message));
    }

    var input = new TaskInput(
        dto.Title,
        dto.TaskType,
        dto.EstimatedDurationMinutes,
        dto.DeadlineUtc,
        dto.Urgency,
        dto.Importance,
        LastWorkedOnUtc: null);

    var id = repo.AddTask(input);
    return Results.Ok(new { id });
});

// POST /api/tasks/{id}/complete — mark a task as done, optionally record actual duration
app.MapPost("/api/tasks/{id}/complete", (int id, CompleteTaskDto? dto, TaskRepository repo) =>
{
    try
    {
        var (taskType, estimatedMinutes) = repo.MarkComplete(id);

        if (dto?.ActualDurationMinutes is > 0)
        {
            repo.RecordActualDuration(taskType, estimatedMinutes, dto.ActualDurationMinutes.Value);
        }

        return Results.Ok();
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new ApiError(ex.Message));
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new ApiError(ex.Message));
    }
});

// POST /api/tasks/{id}/dependency — add a dependency edge; returns 400 on cycle
app.MapPost("/api/tasks/{id}/dependency", (int id, AddDependencyDto dto, TaskRepository repo) =>
{
    try
    {
        InputValidator.ValidateDependency(id, dto.DependsOnTaskId);
        repo.AddDependency(id, dto.DependsOnTaskId);
        return Results.Ok();
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new ApiError(ex.Message));
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new ApiError(ex.Message));
    }
});

// DELETE /api/tasks/{id} — remove a task
app.MapDelete("/api/tasks/{id}", (int id, TaskRepository repo) =>
{
    if (!repo.DeleteTask(id))
        return Results.NotFound(new ApiError($"Task {id} not found."));
    return Results.Ok();
});

// PATCH /api/tasks/{id} — update a task properties
app.MapPatch("/api/tasks/{id}", (int id, UpdateTaskDto dto, TaskRepository repo) =>
{
    try
    {
        InputValidator.ValidateTaskUpdate(dto);
        repo.UpdateTask(id, dto.DeadlineUtc, dto.Urgency, dto.Importance, dto.EstimatedDurationMinutes);
        return Results.Ok();
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new ApiError(ex.Message));
    }
});

app.Run("http://localhost:5000");

// ── DTOs ──────────────────────────────────────────────────────────────────────

public sealed record TaskInputDto(
    string Title,
    string TaskType,
    int EstimatedDurationMinutes,
    DateTime DeadlineUtc,
    double Urgency,
    double Importance);

public sealed record UpdateTaskDto(
    DateTime DeadlineUtc,
    double Urgency,
    double Importance,
    int? EstimatedDurationMinutes);

public sealed record CompleteTaskDto(int? ActualDurationMinutes);

public sealed record AddDependencyDto(int DependsOnTaskId);

public sealed record ApiError(string Message);
