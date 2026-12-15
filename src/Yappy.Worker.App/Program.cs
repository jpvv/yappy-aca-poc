using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Yappy.Processing;
using Yappy.Worker.App;

var host = Host.CreateDefaultBuilder(args)
    .ConfigureServices((context, services) =>
    {
        var config = context.Configuration;
        
        // Service Bus
        var serviceBusNamespace = config["ServiceBusNamespace"] ?? 
            throw new InvalidOperationException("ServiceBusNamespace not configured");
        var queueName = config["QueueName"] ?? "yappy-tasks";
        
        var serviceBusUri = new Uri($"sb://{serviceBusNamespace}.servicebus.windows.net/");
        services.AddSingleton(new ServiceBusClient(serviceBusNamespace + ".servicebus.windows.net", new DefaultAzureCredential()));

        // SQL Database
        var connectionString = config["SqlConnectionString"] ?? 
            throw new InvalidOperationException("SqlConnectionString not configured");
        services.AddSingleton(new TaskRepository(connectionString));

        // Task Executor and Processor
        services.AddScoped<ITaskExecutor, SimulatedTaskExecutor>();
        services.AddScoped<TaskProcessor>();

        // Worker options
        var workerOptions = new WorkerOptions
        {
            QueueName = queueName,
            MaxConcurrentCalls = int.Parse(config["MaxConcurrentCalls"] ?? "1"),
            MaxLockRenewalHours = int.Parse(config["MaxLockRenewalHours"] ?? "24")
        };
        services.AddSingleton(workerOptions);

        // Background service
        services.AddHostedService<ConsumerWorker>();
    })
    .ConfigureAppConfiguration(config =>
    {
        config.AddJsonFile("appsettings.json", optional: true)
              .AddEnvironmentVariables();
    })
    .ConfigureLogging(logging =>
    {
        logging.AddConsole();
    })
    .Build();

// Set shutdown timeout just below ACA grace period
host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.Register(() =>
{
    Console.WriteLine($"Shutdown signal received at {DateTime.UtcNow:O}");
});

await host.RunAsync();

