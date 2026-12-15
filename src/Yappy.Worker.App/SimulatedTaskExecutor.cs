using Microsoft.Extensions.Logging;
using System.Text.Json;
using Yappy.Contracts;
using Yappy.Processing;

namespace Yappy.Worker.App;

public class SimulatedTaskExecutor : ITaskExecutor
{
    private readonly ILogger<SimulatedTaskExecutor> _logger;
    private readonly string _outputDirectory;

    public SimulatedTaskExecutor(ILogger<SimulatedTaskExecutor> logger)
    {
        _logger = logger;
        _outputDirectory = "/mnt/yappy";
        if (!Directory.Exists(_outputDirectory))
        {
            Directory.CreateDirectory(_outputDirectory);
        }
    }

    public async Task ExecuteAsync(Guid taskId, string taskData, int startStep, CancellationToken cancellationToken)
    {
        var taskMsg = JsonSerializer.Deserialize<TaskMessage>(taskData);
        if (taskMsg == null)
        {
            throw new InvalidOperationException("Failed to deserialize task message");
        }

        _logger.LogInformation("Starting task {TaskId} from step {StartStep} for {DurationSeconds}s", 
            taskId, startStep, taskMsg.DurationSeconds);

        // Simulate the task execution in steps
        var stepDurationMs = 10000; // 10 seconds per step for checkpoint
        var totalSteps = (taskMsg.DurationSeconds * 1000) / stepDurationMs;

        for (int step = startStep; step < totalSteps; step++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Simulate work
            await Task.Delay(stepDurationMs, cancellationToken);

            _logger.LogInformation("Task {TaskId} completed step {Step}/{Total}", taskId, step + 1, totalSteps);
        }

        // Write output file
        var outputPath = Path.Combine(_outputDirectory, Path.GetFileName(taskMsg.OutputPath));
        var outputDir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        // Write to temp file first, then rename for atomicity
        var tempPath = outputPath + ".tmp";
        await File.WriteAllTextAsync(tempPath, JsonSerializer.Serialize(new 
        { 
            taskMsg.TaskId, 
            Completed = DateTime.UtcNow,
            Steps = totalSteps 
        }), cancellationToken);

        File.Move(tempPath, outputPath, overwrite: true);
        _logger.LogInformation("Task {TaskId} output written to {OutputPath}", taskId, outputPath);
    }
}
