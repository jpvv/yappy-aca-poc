using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Yappy.Contracts;
using Yappy.Processing;

namespace Yappy.Worker.App;

public class ConsumerWorker : BackgroundService
{
    private readonly ServiceBusProcessor _processor;
    private readonly TaskProcessor _taskProcessor;
    private readonly ILogger<ConsumerWorker> _logger;
    private readonly WorkerOptions _options;

    public ConsumerWorker(ServiceBusClient client, TaskProcessor taskProcessor,
                          WorkerOptions options, ILogger<ConsumerWorker> logger)
    {
        _taskProcessor = taskProcessor;
        _logger = logger;
        _options = options;

        _processor = client.CreateProcessor(options.QueueName, new ServiceBusProcessorOptions
        {
            AutoCompleteMessages = false,
            MaxConcurrentCalls = options.MaxConcurrentCalls,
            MaxAutoLockRenewalDuration = TimeSpan.FromHours(options.MaxLockRenewalHours)
        });

        _processor.ProcessMessageAsync += OnMessageAsync;
        _processor.ProcessErrorAsync += OnErrorAsync;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("ConsumerWorker starting at {Time}", DateTime.UtcNow);
        
        await _processor.StartProcessingAsync(stoppingToken);
        
        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Shutdown requested at {Utc}. Stopping intake.", DateTime.UtcNow);
        }

        await _processor.StopProcessingAsync();
        _logger.LogInformation("ConsumerWorker stopped at {Time}", DateTime.UtcNow);
    }

    private async Task OnMessageAsync(ProcessMessageEventArgs args)
    {
        try
        {
            _logger.LogInformation("Processing message {MessageId} with delivery count {DeliveryCount}",
                args.Message.MessageId, args.Message.DeliveryCount);

            var result = await _taskProcessor.ProcessAsync(args.Message, args.CancellationToken);

            if (result == ProcessResult.Completed || result == ProcessResult.AlreadyCompleted)
            {
                await args.CompleteMessageAsync(args.Message);
                _logger.LogInformation("Message {MessageId} completed", args.Message.MessageId);
            }
            else
            {
                _logger.LogWarning("Message {MessageId} interrupted - will be redelivered", args.Message.MessageId);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing message {MessageId}", args.Message.MessageId);
        }
    }

    private Task OnErrorAsync(ProcessErrorEventArgs args)
    {
        _logger.LogError(args.Exception, "Service Bus error: {Source}", args.ErrorSource);
        return Task.CompletedTask;
    }
}

public class WorkerOptions
{
    public string QueueName { get; set; } = "yappy-tasks";
    public int MaxConcurrentCalls { get; set; } = 1;
    public int MaxLockRenewalHours { get; set; } = 24;
}
