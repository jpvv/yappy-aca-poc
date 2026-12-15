using Azure.Messaging.ServiceBus;
using Yappy.Contracts;

namespace Yappy.Processing;

public class TaskProcessor
{
    private readonly TaskRepository _repository;
    private readonly ITaskExecutor _executor;

    public TaskProcessor(TaskRepository repository, ITaskExecutor executor)
    {
        _repository = repository;
        _executor = executor;
    }

    public async Task<ProcessResult> ProcessAsync(ServiceBusReceivedMessage message, CancellationToken cancellationToken)
    {
        var taskId = Guid.Parse(message.Subject ?? message.MessageId);
        var body = message.Body.ToString();
        
        return await ProcessAsync(taskId, body, message.DeliveryCount, cancellationToken);
    }

    public async Task<ProcessResult> ProcessAsync(Guid taskId, string taskData, int deliveryCount, CancellationToken cancellationToken)
    {
        var replicaId = Environment.GetEnvironmentVariable("HOSTNAME") ?? "unknown";

        // Record receipt event
        await _repository.RecordEventAsync(taskId, "Received", replicaId, null, deliveryCount, null);

        // Try to claim the task
        if (!await _repository.ClaimTaskAsync(taskId, replicaId))
        {
            // Task already completed or in process by someone else
            return ProcessResult.AlreadyCompleted;
        }

        await _repository.RecordEventAsync(taskId, "Claimed", replicaId, null, deliveryCount, null);

        try
        {
            // Load checkpoint if any
            var checkpoint = await _repository.LoadCheckpointAsync(taskId);
            var startStep = checkpoint?.Step + 1 ?? 0;

            // Execute the task from the checkpoint
            await _executor.ExecuteAsync(taskId, taskData, startStep, cancellationToken);

            // Mark as completed
            await _repository.MarkCompletedAsync(taskId);
            await _repository.RecordEventAsync(taskId, "Completed", replicaId, null, deliveryCount, null);

            return ProcessResult.Completed;
        }
        catch (OperationCanceledException)
        {
            await _repository.RecordEventAsync(taskId, "Interrupted", replicaId, null, deliveryCount, "Cancellation requested");
            return ProcessResult.Interrupted;
        }
        catch (Exception ex)
        {
            await _repository.MarkFailedAsync(taskId, ex.Message);
            await _repository.RecordEventAsync(taskId, "Failed", replicaId, null, deliveryCount, ex.Message);
            return ProcessResult.Interrupted;
        }
    }
}

public interface ITaskExecutor
{
    Task ExecuteAsync(Guid taskId, string taskData, int startStep, CancellationToken cancellationToken);
}
