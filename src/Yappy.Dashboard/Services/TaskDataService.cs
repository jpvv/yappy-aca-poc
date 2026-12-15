using Microsoft.Data.SqlClient;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Yappy.Dashboard.Services;

public class TaskDataService
{
    private readonly string _connectionString;
    private readonly bool _useMockData;

    public TaskDataService(string connectionString)
    {
        _connectionString = connectionString;
        _useMockData = string.IsNullOrEmpty(connectionString) || connectionString.Contains("localhost");
    }

    private List<TaskRunDto> GetMockTasks()
    {
        return new List<TaskRunDto>
        {
            new TaskRunDto 
            { 
                TaskId = Guid.NewGuid(),
                Status = "Completed",
                OwnerId = "producer-1",
                Attempt = 1,
                StartedUtc = DateTime.UtcNow.AddMinutes(-5),
                CompletedUtc = DateTime.UtcNow.AddMinutes(-4),
                Error = null
            },
            new TaskRunDto 
            { 
                TaskId = Guid.NewGuid(),
                Status = "Processing",
                OwnerId = "producer-1",
                Attempt = 1,
                StartedUtc = DateTime.UtcNow.AddMinutes(-2),
                CompletedUtc = null,
                Error = null
            },
            new TaskRunDto 
            { 
                TaskId = Guid.NewGuid(),
                Status = "Pending",
                OwnerId = "producer-1",
                Attempt = 1,
                StartedUtc = null,
                CompletedUtc = null,
                Error = null
            },
            new TaskRunDto 
            { 
                TaskId = Guid.NewGuid(),
                Status = "Completed",
                OwnerId = "producer-1",
                Attempt = 1,
                StartedUtc = DateTime.UtcNow.AddMinutes(-10),
                CompletedUtc = DateTime.UtcNow.AddMinutes(-8),
                Error = null
            },
            new TaskRunDto 
            { 
                TaskId = Guid.NewGuid(),
                Status = "Failed",
                OwnerId = "producer-1",
                Attempt = 2,
                StartedUtc = DateTime.UtcNow.AddMinutes(-15),
                CompletedUtc = DateTime.UtcNow.AddMinutes(-14),
                Error = "Task execution timeout"
            }
        };
    }

    public async Task<List<TaskRunDto>> GetAllTasksAsync()
    {
        if (_useMockData)
        {
            return await Task.FromResult(GetMockTasks());
        }

        var tasks = new List<TaskRunDto>();

        using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        using var command = new SqlCommand(
            @"SELECT TOP 100 TaskId, Status, OwnerId, Attempt, StartedUtc, CompletedUtc, Error 
              FROM dbo.TaskRun 
              ORDER BY StartedUtc DESC", connection);

        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            tasks.Add(new TaskRunDto
            {
                TaskId = reader.GetGuid(0),
                Status = reader.GetString(1),
                OwnerId = reader.IsDBNull(2) ? null : reader.GetString(2),
                Attempt = reader.GetInt32(3),
                StartedUtc = reader.IsDBNull(4) ? null : reader.GetDateTime(4),
                CompletedUtc = reader.IsDBNull(5) ? null : reader.GetDateTime(5),
                Error = reader.IsDBNull(6) ? null : reader.GetString(6)
            });
        }

        return tasks;
    }

    public async Task<TaskRunDto?> GetTaskByIdAsync(Guid taskId)
    {
        if (_useMockData)
        {
            return await Task.FromResult(GetMockTasks().FirstOrDefault(t => t.TaskId == taskId));
        }

        using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        using var command = new SqlCommand(
            "SELECT TaskId, Status, OwnerId, Attempt, StartedUtc, CompletedUtc, Error FROM dbo.TaskRun WHERE TaskId = @TaskId",
            connection);

        command.Parameters.AddWithValue("@TaskId", taskId);

        using var reader = await command.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            return new TaskRunDto
            {
                TaskId = reader.GetGuid(0),
                Status = reader.GetString(1),
                OwnerId = reader.IsDBNull(2) ? null : reader.GetString(2),
                Attempt = reader.GetInt32(3),
                StartedUtc = reader.IsDBNull(4) ? null : reader.GetDateTime(4),
                CompletedUtc = reader.IsDBNull(5) ? null : reader.GetDateTime(5),
                Error = reader.IsDBNull(6) ? null : reader.GetString(6)
            };
        }

        return null;
    }

    public async Task<List<TaskEventDto>> GetTaskEventsAsync(Guid taskId)
    {
        if (_useMockData)
        {
            var mockEvents = new List<TaskEventDto>
            {
                new TaskEventDto 
                { 
                    EventType = "Received",
                    ReplicaId = "worker-1",
                    DeliveryCount = 1,
                    Detail = "Message received from queue",
                    TimestampUtc = DateTime.UtcNow.AddMinutes(-2)
                },
                new TaskEventDto 
                { 
                    EventType = "Processing",
                    ReplicaId = "worker-1",
                    DeliveryCount = 1,
                    Detail = "Task processing started",
                    TimestampUtc = DateTime.UtcNow.AddMinutes(-1)
                }
            };
            return await Task.FromResult(mockEvents);
        }

        var events = new List<TaskEventDto>();

        using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        using var command = new SqlCommand(
            @"SELECT EventType, ReplicaId, DeliveryCount, Detail, TimestampUtc 
              FROM dbo.TaskEvent 
              WHERE TaskId = @TaskId 
              ORDER BY TimestampUtc",
            connection);

        command.Parameters.AddWithValue("@TaskId", taskId);

        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            events.Add(new TaskEventDto
            {
                EventType = reader.GetString(0),
                ReplicaId = reader.IsDBNull(1) ? null : reader.GetString(1),
                DeliveryCount = reader.IsDBNull(2) ? (int?)null : reader.GetInt32(2),
                Detail = reader.IsDBNull(3) ? null : reader.GetString(3),
                TimestampUtc = reader.GetDateTime(4)
            });
        }

        return events;
    }

    public async Task<DashboardStatsDto> GetStatsAsync()
    {
        if (_useMockData)
        {
            var tasks = GetMockTasks();
            return await Task.FromResult(new DashboardStatsDto
            {
                Total = tasks.Count,
                Pending = tasks.Count(t => t.Status == "Pending"),
                Processing = tasks.Count(t => t.Status == "Processing"),
                Completed = tasks.Count(t => t.Status == "Completed"),
                Failed = tasks.Count(t => t.Status == "Failed")
            });
        }

        using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        using var command = new SqlCommand(
            @"SELECT 
                COUNT(*) as Total,
                SUM(CASE WHEN Status = 'Pending' THEN 1 ELSE 0 END) as Pending,
                SUM(CASE WHEN Status = 'Processing' THEN 1 ELSE 0 END) as Processing,
                SUM(CASE WHEN Status = 'Completed' THEN 1 ELSE 0 END) as Completed,
                SUM(CASE WHEN Status = 'Failed' THEN 1 ELSE 0 END) as Failed
              FROM dbo.TaskRun",
            connection);

        using var reader = await command.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            return new DashboardStatsDto
            {
                Total = reader.GetInt32(0),
                Pending = reader.GetInt32(1),
                Processing = reader.GetInt32(2),
                Completed = reader.GetInt32(3),
                Failed = reader.GetInt32(4)
            };
        }

        return new DashboardStatsDto();
    }
}

public class TaskRunDto
{
    public Guid TaskId { get; set; }
    public string Status { get; set; } = "";
    public string? OwnerId { get; set; }
    public int Attempt { get; set; }
    public DateTime? StartedUtc { get; set; }
    public DateTime? CompletedUtc { get; set; }
    public string? Error { get; set; }

    public string StatusBadgeClass => Status switch
    {
        "Pending" => "badge-warning",
        "Processing" => "badge-info",
        "Completed" => "badge-success",
        "Failed" => "badge-danger",
        _ => "badge-secondary"
    };

    public string StatusIcon => Status switch
    {
        "Pending" => "⏳",
        "Processing" => "⚙️",
        "Completed" => "✅",
        "Failed" => "❌",
        _ => "❓"
    };

    public TimeSpan? Duration => CompletedUtc.HasValue && StartedUtc.HasValue
        ? CompletedUtc.Value - StartedUtc.Value
        : null;
}

public class TaskEventDto
{
    public string EventType { get; set; } = "";
    public string? ReplicaId { get; set; }
    public int? DeliveryCount { get; set; }
    public string? Detail { get; set; }
    public DateTime TimestampUtc { get; set; }

    public string EventIcon => EventType switch
    {
        "Received" => "📨",
        "Claimed" => "🔒",
        "Checkpoint" => "💾",
        "Completed" => "✅",
        "Failed" => "❌",
        "Interrupted" => "⏸️",
        _ => "📝"
    };
}

public class DashboardStatsDto
{
    public int Total { get; set; }
    public int Pending { get; set; }
    public int Processing { get; set; }
    public int Completed { get; set; }
    public int Failed { get; set; }

    public double SuccessRate => Total > 0 ? (Completed * 100.0) / Total : 0;
    public double ErrorRate => Total > 0 ? (Failed * 100.0) / Total : 0;
}
