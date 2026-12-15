using Microsoft.Data.SqlClient;
using System.Data;
using Yappy.Contracts;

namespace Yappy.Processing;

public class TaskRepository
{
    private readonly string _connectionString;

    public TaskRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<bool> ClaimTaskAsync(Guid taskId, string ownerId)
    {
        using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        using var command = new SqlCommand(
            @"UPDATE dbo.TaskRun 
              SET Status = 'Processing', OwnerId = @OwnerId, Attempt = Attempt + 1, StartedUtc = SYSUTCDATETIME()
              WHERE TaskId = @TaskId AND Status IN ('Pending', 'Failed')
              SELECT @@ROWCOUNT", connection);

        command.Parameters.AddWithValue("@TaskId", taskId);
        command.Parameters.AddWithValue("@OwnerId", ownerId);

        var result = await command.ExecuteScalarAsync();
        return (int?)result == 1;
    }

    public async Task<TaskCheckpoint?> LoadCheckpointAsync(Guid taskId)
    {
        using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        using var command = new SqlCommand(
            "SELECT Step, CheckpointData FROM dbo.TaskCheckpoint WHERE TaskId = @TaskId", connection);

        command.Parameters.AddWithValue("@TaskId", taskId);

        using var reader = await command.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            return new TaskCheckpoint
            {
                Step = reader.GetInt32(0),
                Data = reader.IsDBNull(1) ? null : reader.GetString(1)
            };
        }

        return null;
    }

    public async Task SaveCheckpointAsync(Guid taskId, int step, string? checkpointData)
    {
        using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        using var command = new SqlCommand(
            @"UPDATE dbo.TaskCheckpoint 
              SET Step = @Step, CheckpointData = @Data, UpdatedUtc = SYSUTCDATETIME()
              WHERE TaskId = @TaskId
              IF @@ROWCOUNT = 0
              INSERT INTO dbo.TaskCheckpoint (TaskId, Step, CheckpointData, UpdatedUtc)
              VALUES (@TaskId, @Step, @Data, SYSUTCDATETIME())", connection);

        command.Parameters.AddWithValue("@TaskId", taskId);
        command.Parameters.AddWithValue("@Step", step);
        command.Parameters.AddWithValue("@Data", (object?)checkpointData ?? DBNull.Value);

        await command.ExecuteNonQueryAsync();
    }

    public async Task MarkCompletedAsync(Guid taskId)
    {
        using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        using var command = new SqlCommand(
            "UPDATE dbo.TaskRun SET Status = 'Completed', CompletedUtc = SYSUTCDATETIME() WHERE TaskId = @TaskId",
            connection);

        command.Parameters.AddWithValue("@TaskId", taskId);
        await command.ExecuteNonQueryAsync();
    }

    public async Task MarkFailedAsync(Guid taskId, string error)
    {
        using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        using var command = new SqlCommand(
            "UPDATE dbo.TaskRun SET Status = 'Failed', Error = @Error WHERE TaskId = @TaskId",
            connection);

        command.Parameters.AddWithValue("@TaskId", taskId);
        command.Parameters.AddWithValue("@Error", error);
        await command.ExecuteNonQueryAsync();
    }

    public async Task RecordEventAsync(Guid taskId, string eventType, string? replicaId, string? executionId, int? deliveryCount, string? detail)
    {
        using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        using var command = new SqlCommand(
            @"INSERT INTO dbo.TaskEvent (TaskId, EventType, ReplicaId, ExecutionId, DeliveryCount, Detail, TimestampUtc)
              VALUES (@TaskId, @EventType, @ReplicaId, @ExecutionId, @DeliveryCount, @Detail, SYSUTCDATETIME())",
            connection);

        command.Parameters.AddWithValue("@TaskId", taskId);
        command.Parameters.AddWithValue("@EventType", eventType);
        command.Parameters.AddWithValue("@ReplicaId", (object?)replicaId ?? DBNull.Value);
        command.Parameters.AddWithValue("@ExecutionId", (object?)executionId ?? DBNull.Value);
        command.Parameters.AddWithValue("@DeliveryCount", (object?)deliveryCount ?? DBNull.Value);
        command.Parameters.AddWithValue("@Detail", (object?)detail ?? DBNull.Value);

        await command.ExecuteNonQueryAsync();
    }
}

public class TaskCheckpoint
{
    public int Step { get; set; }
    public string? Data { get; set; }
}
