using Microsoft.Data.Sqlite;

public sealed class TaskRepository
{

    private const double EwmaAlpha = 0.40;
    private readonly string _connectionString;

    public TaskRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON;";
        pragma.ExecuteNonQuery();
        return connection;
    }

    public void Initialize()
    {
        using var connection = OpenConnection();

        using (var walCmd = connection.CreateCommand())
        {
            walCmd.CommandText = "PRAGMA journal_mode=WAL;";
            walCmd.ExecuteNonQuery();
        }

        var sql = @"
CREATE TABLE IF NOT EXISTS Tasks (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Title TEXT NOT NULL,
    TaskType TEXT NOT NULL,
    EstimatedDurationMinutes INTEGER NOT NULL,
    AdjustedDurationMinutes REAL NOT NULL,
    DeadlineUtc TEXT NOT NULL,
    Urgency REAL NOT NULL,
    Importance REAL NOT NULL,
    CreatedUtc TEXT NOT NULL,
    LastWorkedOnUtc TEXT NULL,
    IsCompleted INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE IF NOT EXISTS Dependencies (
    TaskId INTEGER NOT NULL,
    DependsOnTaskId INTEGER NOT NULL,
    PRIMARY KEY (TaskId, DependsOnTaskId),
    FOREIGN KEY (TaskId) REFERENCES Tasks(Id) ON DELETE CASCADE,
    FOREIGN KEY (DependsOnTaskId) REFERENCES Tasks(Id) ON DELETE CASCADE,
    CHECK (TaskId <> DependsOnTaskId)
);

CREATE TABLE IF NOT EXISTS TaskTypeStats (
    TaskType TEXT PRIMARY KEY,
    EwmaMinutes REAL NOT NULL,
    SampleCount INTEGER NOT NULL
);
";

        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        // Idempotent migrations for the Welford-variance columns added in
        // Milestone C. Existing rows default to RawMean=EwmaMinutes and
        // RawM2=0 so that variance is treated as zero (insufficient samples)
        // until at least one new actual duration is recorded.
        EnsureColumn(connection, "TaskTypeStats", "RawMeanMinutes", "REAL", "0.0");
        EnsureColumn(connection, "TaskTypeStats", "RawM2Minutes", "REAL", "0.0");
    }

    private static void EnsureColumn(SqliteConnection connection, string table, string column, string type, string defaultExpr)
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var info = connection.CreateCommand())
        {
            info.CommandText = $"PRAGMA table_info({table});";
            using var reader = info.ExecuteReader();
            while (reader.Read())
            {
                existing.Add(reader.GetString(1));
            }
        }

        if (existing.Contains(column))
        {
            return;
        }

        using var alter = connection.CreateCommand();
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {type} NOT NULL DEFAULT {defaultExpr};";
        alter.ExecuteNonQuery();
    }

    public int AddTask(TaskInput input)
    {
        using var connection = OpenConnection();
        var adjusted = ResolveAdjustedDuration(connection, input.TaskType, input.EstimatedDurationMinutes);

        using var command = connection.CreateCommand();
        command.CommandText = @"
    INSERT INTO Tasks (
    Title, TaskType, EstimatedDurationMinutes, AdjustedDurationMinutes,
    DeadlineUtc, Urgency, Importance, CreatedUtc, LastWorkedOnUtc, IsCompleted
    )
    VALUES (
    $title, $taskType, $estimated, $adjusted,
    $deadlineUtc, $urgency, $importance, $createdUtc, $lastWorkedOnUtc, 0
    );
    SELECT last_insert_rowid();";

        command.Parameters.AddWithValue("$title", input.Title);
        command.Parameters.AddWithValue("$taskType", input.TaskType);
        command.Parameters.AddWithValue("$estimated", input.EstimatedDurationMinutes);
        command.Parameters.AddWithValue("$adjusted", adjusted);
        command.Parameters.AddWithValue("$deadlineUtc", input.DeadlineUtc.ToString("O"));
        command.Parameters.AddWithValue("$urgency", input.Urgency);
        command.Parameters.AddWithValue("$importance", input.Importance);
        command.Parameters.AddWithValue("$createdUtc", DateTime.UtcNow.ToString("O"));
        command.Parameters.AddWithValue("$lastWorkedOnUtc", (object?)input.LastWorkedOnUtc?.ToString("O") ?? DBNull.Value);

        return Convert.ToInt32(command.ExecuteScalar());
    }

    public void AddDependency(int taskId, int dependsOnTaskId)
    {
        using var connection = OpenConnection();
        using var tx = connection.BeginTransaction();

        if (!TaskExists(connection, tx, taskId))
            throw new ArgumentException($"Task {taskId} not found.");

        if (!TaskExists(connection, tx, dependsOnTaskId))
            throw new ArgumentException($"Task {dependsOnTaskId} not found.");

        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = tx;
            insert.CommandText = @"
INSERT INTO Dependencies(TaskId, DependsOnTaskId)
VALUES ($taskId, $dependsOnTaskId);";
            insert.Parameters.AddWithValue("$taskId", taskId);
            insert.Parameters.AddWithValue("$dependsOnTaskId", dependsOnTaskId);
            insert.ExecuteNonQuery();
        }

        var snapshot = LoadSnapshot(connection, tx);
        if (GraphAlgorithms.HasCycle(snapshot.Tasks.Select(t => t.Id), snapshot.Dependencies))
        {
            tx.Rollback();
            throw new InvalidOperationException("Circular dependency detected. Save blocked.");
        }

        tx.Commit();
    }

    private static bool TaskExists(SqliteConnection connection, SqliteTransaction tx, int taskId)
    {
        using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT 1 FROM Tasks WHERE Id = $id LIMIT 1;";
        cmd.Parameters.AddWithValue("$id", taskId);
        return cmd.ExecuteScalar() is not null;
    }

    public void RecordActualDuration(string taskType, int estimatedMinutes, int actualMinutes)
    {
        using var connection = OpenConnection();

        var current = GetTaskTypeStat(connection, taskType);

        // EWMA central estimate (Holt 1957). Cold-start uses the user's estimate.
        var ewmaBaseline = current?.EwmaMinutes ?? estimatedMinutes;
        var updatedEwma = EwmaAlpha * actualMinutes + (1.0 - EwmaAlpha) * ewmaBaseline;

        // Welford accumulator for the raw arithmetic (mean, variance) of
        // observed actual durations (Welford 1962). Used by the log-normal
        // risk model in SchedulerEngine.DueRiskRule.
        var welford = current is null
            ? new OnlineStatistics()
            : new OnlineStatistics(current.SampleCount, current.RawMeanMinutes, current.RawM2Minutes);
        welford.Update(actualMinutes);

        using (var upsert = connection.CreateCommand())
        {
            upsert.CommandText = @"
INSERT INTO TaskTypeStats(TaskType, EwmaMinutes, SampleCount, RawMeanMinutes, RawM2Minutes)
VALUES ($taskType, $ewma, $samples, $rawMean, $rawM2)
ON CONFLICT(TaskType) DO UPDATE SET
    EwmaMinutes    = excluded.EwmaMinutes,
    SampleCount    = excluded.SampleCount,
    RawMeanMinutes = excluded.RawMeanMinutes,
    RawM2Minutes   = excluded.RawM2Minutes;";
            upsert.Parameters.AddWithValue("$taskType", taskType);
            upsert.Parameters.AddWithValue("$ewma", updatedEwma);
            upsert.Parameters.AddWithValue("$samples", welford.SampleCount);
            upsert.Parameters.AddWithValue("$rawMean", welford.Mean);
            upsert.Parameters.AddWithValue("$rawM2", welford.M2);
            upsert.ExecuteNonQuery();
        }

        using var syncPending = connection.CreateCommand();
        syncPending.CommandText = @"
UPDATE Tasks
SET AdjustedDurationMinutes = $adjusted
WHERE TaskType = $taskType AND IsCompleted = 0;";
        syncPending.Parameters.AddWithValue("$adjusted", updatedEwma);
        syncPending.Parameters.AddWithValue("$taskType", taskType);
        syncPending.ExecuteNonQuery();
    }

    public SchedulerSnapshot LoadSnapshot()
    {
        using var connection = OpenConnection();
        return LoadSnapshot(connection, tx: null);
    }

    private SchedulerSnapshot LoadSnapshot(SqliteConnection connection, SqliteTransaction? tx)
    {
        var tasks = new List<TaskItem>();
        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = @"
SELECT Id, Title, TaskType, EstimatedDurationMinutes, AdjustedDurationMinutes,
       DeadlineUtc, Urgency, Importance, CreatedUtc, LastWorkedOnUtc, IsCompleted
FROM Tasks;";

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                tasks.Add(ReadTaskItem(reader));
            }
        }

        var deps = new List<Dependency>();
        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT TaskId, DependsOnTaskId FROM Dependencies;";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                deps.Add(new Dependency(reader.GetInt32(0), reader.GetInt32(1)));
            }
        }

        var stats = new List<TaskTypeStat>();
        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = @"
SELECT TaskType, EwmaMinutes, SampleCount, RawMeanMinutes, RawM2Minutes
FROM TaskTypeStats;";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                stats.Add(new TaskTypeStat(
                    TaskType: reader.GetString(0),
                    EwmaMinutes: reader.GetDouble(1),
                    SampleCount: reader.GetInt32(2),
                    RawMeanMinutes: reader.GetDouble(3),
                    RawM2Minutes: reader.GetDouble(4)));
            }
        }

        return new SchedulerSnapshot(tasks, deps, stats);
    }

    public IReadOnlyList<TaskItem> GetAllTasks()
    {
        using var connection = OpenConnection();
        var tasks = new List<TaskItem>();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
SELECT Id, Title, TaskType, EstimatedDurationMinutes, AdjustedDurationMinutes,
       DeadlineUtc, Urgency, Importance, CreatedUtc, LastWorkedOnUtc, IsCompleted
FROM Tasks;";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            tasks.Add(ReadTaskItem(reader));
        }
        return tasks;
    }

    // Returns (TaskType, EstimatedDurationMinutes) so the caller can optionally
    // record actual duration via RecordActualDuration().
    public (string TaskType, int EstimatedDurationMinutes) MarkComplete(int taskId)
    {
        if (taskId <= 0)
            throw new ArgumentException("Task ID must be greater than 0.");

        using var connection = OpenConnection();
        using var tx = connection.BeginTransaction();

        string? taskType = null;
        int estimatedDuration = 0;

        using (var select = connection.CreateCommand())
        {
            select.Transaction = tx;
            select.CommandText = "SELECT TaskType, EstimatedDurationMinutes, IsCompleted FROM Tasks WHERE Id = $id;";
            select.Parameters.AddWithValue("$id", taskId);
            using var reader = select.ExecuteReader();
            if (!reader.Read())
            {
                tx.Rollback();
                throw new ArgumentException($"Task {taskId} not found.");
            }
            taskType = reader.GetString(0);
            estimatedDuration = reader.GetInt32(1);
            if (reader.GetInt32(2) == 1)
            {
                tx.Rollback();
                throw new InvalidOperationException($"Task {taskId} is already completed.");
            }
        }

        using var update = connection.CreateCommand();
        update.Transaction = tx;
        update.CommandText = "UPDATE Tasks SET IsCompleted = 1, LastWorkedOnUtc = $now WHERE Id = $id;";
        update.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
        update.Parameters.AddWithValue("$id", taskId);
        update.ExecuteNonQuery();

        tx.Commit();
        return (taskType, estimatedDuration);
    }

    public bool DeleteTask(int taskId)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Tasks WHERE Id = $id;";
        command.Parameters.AddWithValue("$id", taskId);
        return command.ExecuteNonQuery() > 0;
    }

    public void UpdateTask(int taskId, DateTime newDeadline, double urgency, double importance, int? newEstimatedDurationMinutes = null)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();

        var sql = "UPDATE Tasks SET DeadlineUtc = $deadline, Urgency = $urgency, Importance = $importance";
        command.Parameters.AddWithValue("$deadline", newDeadline.ToString("O"));
        command.Parameters.AddWithValue("$urgency", urgency);
        command.Parameters.AddWithValue("$importance", importance);
        command.Parameters.AddWithValue("$id", taskId);

        if (newEstimatedDurationMinutes.HasValue)
        {
            var adjusted = ResolveAdjustedDuration(connection, GetTaskType(connection, taskId), newEstimatedDurationMinutes.Value);
            sql += ", EstimatedDurationMinutes = $estimated, AdjustedDurationMinutes = $adjusted";
            command.Parameters.AddWithValue("$estimated", newEstimatedDurationMinutes.Value);
            command.Parameters.AddWithValue("$adjusted", adjusted);
        }

        command.CommandText = sql + " WHERE Id = $id;";
        command.ExecuteNonQuery();
    }

    private string GetTaskType(SqliteConnection connection, int taskId)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT TaskType FROM Tasks WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", taskId);
        return (string?)cmd.ExecuteScalar() ?? throw new ArgumentException($"Task {taskId} not found.");
    }

    private double ResolveAdjustedDuration(SqliteConnection connection, string taskType, int estimatedMinutes)
    {
        var stat = GetTaskTypeStat(connection, taskType);
        return stat?.EwmaMinutes ?? estimatedMinutes;
    }

    private static TaskItem ReadTaskItem(SqliteDataReader reader)
    {
        return new TaskItem(
            Id: reader.GetInt32(0),
            Title: reader.GetString(1),
            TaskType: reader.GetString(2),
            EstimatedDurationMinutes: reader.GetInt32(3),
            AdjustedDurationMinutes: reader.GetDouble(4),
            DeadlineUtc: DateTime.Parse(reader.GetString(5), null, System.Globalization.DateTimeStyles.RoundtripKind),
            Urgency: reader.GetDouble(6),
            Importance: reader.GetDouble(7),
            CreatedUtc: DateTime.Parse(reader.GetString(8), null, System.Globalization.DateTimeStyles.RoundtripKind),
            LastWorkedOnUtc: reader.IsDBNull(9)
                ? null
                : DateTime.Parse(reader.GetString(9), null, System.Globalization.DateTimeStyles.RoundtripKind),
            IsCompleted: reader.GetInt32(10) == 1);
    }

    private static TaskTypeStat? GetTaskTypeStat(SqliteConnection connection, string taskType)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
SELECT TaskType, EwmaMinutes, SampleCount, RawMeanMinutes, RawM2Minutes
FROM TaskTypeStats
WHERE TaskType = $taskType;";
        cmd.Parameters.AddWithValue("$taskType", taskType);

        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return new TaskTypeStat(
            TaskType: reader.GetString(0),
            EwmaMinutes: reader.GetDouble(1),
            SampleCount: reader.GetInt32(2),
            RawMeanMinutes: reader.GetDouble(3),
            RawM2Minutes: reader.GetDouble(4));
    }
}
