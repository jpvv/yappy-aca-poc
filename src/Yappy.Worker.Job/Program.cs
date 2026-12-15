using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using Yappy.Contracts;
using Yappy.Processing;

// Configuration
var config = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json", optional: true)
    .AddEnvironmentVariables()
    .Build();

var serviceBusNamespace = config["ServiceBusNamespace"] ?? 
    throw new InvalidOperationException("ServiceBusNamespace not configured");
var queueName = config["QueueName"] ?? "yappy-tasks";
var sqlConnectionString = config["SqlConnectionString"] ?? 
    throw new InvalidOperationException("SqlConnectionString not configured");

// Logging
using var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
var logger = loggerFactory.CreateLogger("Yappy.Worker.Job");

logger.LogInformation("Starting Yappy Worker Job (Variant B - Event-Driven ACA Job)");
logger.LogInformation("Service Bus: {Namespace}", serviceBusNamespace);
logger.LogInformation("Queue: {Queue}", queueName);

// Initialize clients
var serviceBusClient = new ServiceBusClient($"{serviceBusNamespace}.servicebus.windows.net", new DefaultAzureCredential());
var receiver = serviceBusClient.CreateReceiver(queueName, new ServiceBusReceiverOptions 
{ 
    ReceiveMode = ServiceBusReceiveMode.PeekLock,
    PrefetchCount = 10
});

var taskRepository = new TaskRepository(sqlConnectionString);
var executor = new JobTaskExecutor(logger);
var processor = new TaskProcessor(taskRepository, executor);

var replicaId = Environment.GetEnvironmentVariable("HOSTNAME") ?? Environment.GetEnvironmentVariable("COMPUTERNAME") ?? "job-instance";
var maxMessages = int.Parse(config["MaxMessagesPerJob"] ?? "0"); // 0 = process until queue empty
var receiveTimeout = TimeSpan.FromSeconds(int.Parse(config["ReceiveTimeoutSeconds"] ?? "5"));

var processedCount = 0;
var failedCount = 0;
var sw = Stopwatch.StartNew();

logger.LogInformation("Job started. Processing mode: {Mode}", maxMessages == 0 ? "Process all available messages" : $"Process up to {maxMessages} messages");

try
{
    while (maxMessages == 0 || processedCount < maxMessages)
    {
        try
        {
            // Receive message with timeout
            var message = await receiver.ReceiveMessageAsync(receiveTimeout);
            
            if (message == null)
            {
                logger.LogInformation("No more messages available. Job complete.");
                break;
            }

            processedCount++;
            logger.LogInformation("Received message {Count}/{Max}: {MessageId}", 
                processedCount, maxMessages == 0 ? "∞" : maxMessages.ToString(), message.MessageId);

            try
            {
                // Process the message
                var result = await processor.ProcessAsync(message, CancellationToken.None);

                if (result == ProcessResult.Completed || result == ProcessResult.AlreadyCompleted)
                {
                    await receiver.CompleteMessageAsync(message);
                    logger.LogInformation("Message {MessageId} completed successfully", message.MessageId);
                }
                else
                {
                    await receiver.DeadLetterMessageAsync(message, "Job processing interrupted");
                    logger.LogWarning("Message {MessageId} interrupted - dead-lettered", message.MessageId);
                    failedCount++;
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error processing message {MessageId}", message.MessageId);
                
                // Dead-letter after max retries
                if (message.DeliveryCount >= 5)
                {
                    await receiver.DeadLetterMessageAsync(message, $"Max retries exceeded: {ex.Message}");
                    logger.LogError("Message {MessageId} dead-lettered after {Attempts} attempts", 
                        message.MessageId, message.DeliveryCount);
                    failedCount++;
                }
                else
                {
                    await receiver.AbandonMessageAsync(message);
                    logger.LogWarning("Message {MessageId} abandoned for redelivery (attempt {Attempt}/5)", 
                        message.MessageId, message.DeliveryCount);
                }
            }
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("Receive operation cancelled");
            break;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error receiving message");
            await Task.Delay(1000); // Brief delay before retry
        }
    }

    sw.Stop();

    logger.LogInformation("Job completed");
    logger.LogInformation("Summary:");
    logger.LogInformation("  Processed: {Processed}", processedCount);
    logger.LogInformation("  Failed: {Failed}", failedCount);
    logger.LogInformation("  Duration: {Duration}ms", sw.ElapsedMilliseconds);
    logger.LogInformation("  Throughput: {Throughput:F2} msgs/sec", processedCount / sw.Elapsed.TotalSeconds);

    Environment.Exit(processedCount > 0 && failedCount == 0 ? 0 : 1);
}
catch (Exception ex)
{
    logger.LogCritical(ex, "Fatal error in job execution");
    Environment.Exit(1);
}
finally
{
    await receiver.DisposeAsync();
    await serviceBusClient.DisposeAsync();
    logger.LogInformation("Resources cleaned up. Exiting.");
}

// Job-specific task executor
public class JobTaskExecutor : ITaskExecutor
{
    private readonly ILogger _logger;

    public JobTaskExecutor(ILogger logger)
    {
        _logger = logger;
    }

    public async Task ExecuteAsync(Guid taskId, string taskData, int startStep, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Executing task {TaskId} from step {StartStep}", taskId, startStep);

        try
        {
            // Parse task data
            using var doc = System.Text.Json.JsonDocument.Parse(taskData);
            var root = doc.RootElement;
            
            var executionTimeMs = root.TryGetProperty("ExecutionTimeMs", out var execProp) 
                ? execProp.GetInt32() 
                : 300000;
            var shouldFail = root.TryGetProperty("ShouldFail", out var failProp) 
                ? failProp.GetBoolean() 
                : false;

            var sw = Stopwatch.StartNew();

            // Simulate work with cancellation support
            while (sw.ElapsedMilliseconds < executionTimeMs)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var chunkSize = Math.Min(5000, executionTimeMs - (int)sw.ElapsedMilliseconds);
                await Task.Delay(chunkSize, cancellationToken);
            }

            sw.Stop();

            if (shouldFail)
            {
                throw new InvalidOperationException("Task configured to fail");
            }

            _logger.LogInformation("Task {TaskId} completed in {Duration}ms", taskId, sw.ElapsedMilliseconds);
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Task {TaskId} cancelled", taskId);
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Task {TaskId} failed: {Message}", taskId, ex.Message);
            throw;
        }
    }
}
