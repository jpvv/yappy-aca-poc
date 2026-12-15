using Azure.Messaging.ServiceBus;
using Azure.Identity;
using System.CommandLine;
using System.Diagnostics;
using Yappy.Contracts;

var serviceBusNamespace = Environment.GetEnvironmentVariable("SERVICE_BUS_NAMESPACE") ?? "sb-yappypoc";
var serviceBusConnectionString = Environment.GetEnvironmentVariable("SERVICE_BUS_CONNECTION_STRING");
var queueName = Environment.GetEnvironmentVariable("QUEUE_NAME") ?? "yappy-tasks";

// Create client using connection string if provided, otherwise use DefaultAzureCredential
ServiceBusClient serviceBusClient;
if (!string.IsNullOrEmpty(serviceBusConnectionString))
{
    Console.WriteLine($"Using connection string authentication");
    serviceBusClient = new ServiceBusClient(serviceBusConnectionString);
}
else
{
    Console.WriteLine($"Using DefaultAzureCredential authentication");
    var fullyQualifiedNamespace = $"{serviceBusNamespace}.servicebus.windows.net";
    serviceBusClient = new ServiceBusClient(fullyQualifiedNamespace, new DefaultAzureCredential());
}

var rootCommand = new RootCommand("Yappy Producer - Service Bus Message Producer for Testing");

// Command: send-single
var sendCommand = new Command("send", "Send a single task message");
var taskIdOption = new Option<string?>(new[] { "-t", "--task-id" }, "Task ID (auto-generated if not provided)");
var durationOption = new Option<int>(new[] { "-d", "--duration" }, () => 300, "Task duration in seconds");
var priorityOption = new Option<int>(new[] { "-p", "--priority" }, () => 1, "Task priority (1-5)");
var failOption = new Option<bool>(new[] { "-f", "--fail" }, "Task should fail to simulate error");

sendCommand.AddOption(taskIdOption);
sendCommand.AddOption(durationOption);
sendCommand.AddOption(priorityOption);
sendCommand.AddOption(failOption);

sendCommand.SetHandler(async (taskId, duration, priority, shouldFail) =>
{
    await SendTaskMessage(taskId ?? Guid.NewGuid().ToString(), duration, priority, shouldFail);
}, taskIdOption, durationOption, priorityOption, failOption);

// Command: send-batch
var batchCommand = new Command("batch", "Send multiple task messages");
var countOption = new Option<int>(new[] { "-c", "--count" }, () => 10, "Number of messages to send");
var delayOption = new Option<int>(new[] { "--delay" }, () => 100, "Delay between messages in milliseconds");
var randomFailOption = new Option<double>(new[] { "--fail-rate" }, () => 0.0, "Failure rate (0.0-1.0)");

batchCommand.AddOption(countOption);
batchCommand.AddOption(delayOption);
batchCommand.AddOption(randomFailOption);

batchCommand.SetHandler(async (count, delay, failRate) =>
{
    await SendBatchMessages(count, delay, failRate);
}, countOption, delayOption, randomFailOption);

// Command: stress-test
var stressCommand = new Command("stress", "Run stress test with continuous message sending");
var durationSecOption = new Option<int>(new[] { "-d", "--duration" }, () => 60, "Test duration in seconds");
var throughputOption = new Option<int>(new[] { "--throughput" }, () => 10, "Messages per second target");

stressCommand.AddOption(durationSecOption);
stressCommand.AddOption(throughputOption);

stressCommand.SetHandler(async (duration, throughput) =>
{
    await StressTest(duration, throughput);
}, durationSecOption, throughputOption);

// Command: health-check
var healthCommand = new Command("health", "Check Service Bus connection");
healthCommand.SetHandler(async () =>
{
    await HealthCheck();
});

rootCommand.AddCommand(sendCommand);
rootCommand.AddCommand(batchCommand);
rootCommand.AddCommand(stressCommand);
rootCommand.AddCommand(healthCommand);

await rootCommand.InvokeAsync(args);

// Implementation functions
async Task SendTaskMessage(string taskId, int duration, int priority, bool shouldFail)
{
    try
    {
        var sender = serviceBusClient.CreateSender(queueName);

        var payload = new
        {
            TaskId = taskId,
            ExecutionTimeMs = duration * 1000,
            Priority = priority,
            ShouldFail = shouldFail,
            CreatedAt = DateTime.UtcNow.ToString("O")
        };

        var message = new ServiceBusMessage(System.Text.Json.JsonSerializer.Serialize(payload))
        {
            MessageId = taskId,
            Subject = shouldFail ? "failure-test" : "normal-task",
            ContentType = "application/json"
        };

        Console.WriteLine($"Sending message: {taskId}");
        Console.WriteLine($"  Duration: {duration}s");
        Console.WriteLine($"  Priority: {priority}");
        Console.WriteLine($"  Should Fail: {shouldFail}");

        await sender.SendMessageAsync(message);

        Console.WriteLine($"✅ Message sent successfully to {queueName}");

        await sender.DisposeAsync();
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"❌ Error sending message: {ex.Message}");
        Environment.Exit(1);
    }
}

async Task SendBatchMessages(int count, int delayMs, double failRate)
{
    try
    {
        var sender = serviceBusClient.CreateSender(queueName);

        Console.WriteLine($"Sending {count} messages to {queueName}...");
        Console.WriteLine($"Delay between messages: {delayMs}ms");
        Console.WriteLine($"Failure rate: {failRate:P}");
        Console.WriteLine("");

        var random = new Random();
        var sw = Stopwatch.StartNew();
        var successCount = 0;
        var failCount = 0;

        for (int i = 0; i < count; i++)
        {
            var taskId = Guid.NewGuid().ToString();
            var shouldFail = random.NextDouble() < failRate;
            var duration = random.Next(60, 600);
            var priority = random.Next(1, 6);

            var payload = new
            {
                TaskId = taskId,
                ExecutionTimeMs = duration * 1000,
                Priority = priority,
                ShouldFail = shouldFail,
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            var message = new ServiceBusMessage(System.Text.Json.JsonSerializer.Serialize(payload))
            {
                MessageId = taskId,
                Subject = shouldFail ? "failure-test" : "normal-task",
                ContentType = "application/json"
            };

            await sender.SendMessageAsync(message);

            if (shouldFail)
                failCount++;
            else
                successCount++;

            if ((i + 1) % 10 == 0)
            {
                Console.WriteLine($"  Sent {i + 1}/{count} messages ({successCount} normal, {failCount} failure tests)");
            }

            if (i < count - 1 && delayMs > 0)
            {
                await Task.Delay(delayMs);
            }
        }

        sw.Stop();

        Console.WriteLine("");
        Console.WriteLine($"✅ Batch send completed");
        Console.WriteLine($"  Total: {count} messages");
        Console.WriteLine($"  Success: {successCount}");
        Console.WriteLine($"  Failure tests: {failCount}");
        Console.WriteLine($"  Duration: {sw.ElapsedMilliseconds}ms");
        Console.WriteLine($"  Throughput: {count / sw.Elapsed.TotalSeconds:F2} msgs/sec");

        await sender.DisposeAsync();
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"❌ Error in batch send: {ex.Message}");
        Environment.Exit(1);
    }
}

async Task StressTest(int durationSeconds, int targetThroughput)
{
    try
    {
        var sender = serviceBusClient.CreateSender(queueName);

        Console.WriteLine($"Starting stress test");
        Console.WriteLine($"  Target throughput: {targetThroughput} msgs/sec");
        Console.WriteLine($"  Duration: {durationSeconds}s");
        Console.WriteLine($"  Total target: {durationSeconds * targetThroughput} messages");
        Console.WriteLine("");

        var sw = Stopwatch.StartNew();
        var messageCount = 0;
        var intervalMs = 1000 / targetThroughput;
        var nextSendTime = Stopwatch.GetTimestamp();

        Console.CancelKeyPress += (s, e) => { e.Cancel = true; sw.Stop(); };

        while (sw.Elapsed.TotalSeconds < durationSeconds)
        {
            var now = Stopwatch.GetTimestamp();

            if (now >= nextSendTime)
            {
                var taskId = Guid.NewGuid().ToString();
                var payload = new
                {
                    TaskId = taskId,
                    ExecutionTimeMs = 300000,
                    Priority = 1,
                    ShouldFail = false,
                    CreatedAt = DateTime.UtcNow.ToString("O")
                };

                var message = new ServiceBusMessage(System.Text.Json.JsonSerializer.Serialize(payload))
                {
                    MessageId = taskId,
                    Subject = "stress-test",
                    ContentType = "application/json"
                };

                await sender.SendMessageAsync(message);
                messageCount++;
                nextSendTime = now + (long)(intervalMs * 10000);

                if (messageCount % 50 == 0)
                {
                    var elapsed = sw.Elapsed.TotalSeconds;
                    var actualThroughput = messageCount / elapsed;
                    Console.WriteLine($"  Sent: {messageCount} msgs | Elapsed: {elapsed:F1}s | Actual: {actualThroughput:F2} msgs/sec");
                }
            }
            else
            {
                await Task.Delay(10);
            }
        }

        sw.Stop();

        Console.WriteLine("");
        Console.WriteLine($"✅ Stress test completed");
        Console.WriteLine($"  Total sent: {messageCount}");
        Console.WriteLine($"  Duration: {sw.ElapsedMilliseconds}ms");
        Console.WriteLine($"  Actual throughput: {messageCount / sw.Elapsed.TotalSeconds:F2} msgs/sec");

        await sender.DisposeAsync();
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"❌ Error in stress test: {ex.Message}");
        Environment.Exit(1);
    }
}

async Task HealthCheck()
{
    try
    {
        Console.WriteLine("Checking Service Bus connection...");
        Console.WriteLine($"  Namespace: {serviceBusNamespace}");
        Console.WriteLine($"  Queue: {queueName}");
        Console.WriteLine("");

        var receiver = serviceBusClient.CreateReceiver(queueName, new ServiceBusReceiverOptions { ReceiveMode = ServiceBusReceiveMode.PeekLock });

        // Try to peek at messages without consuming them
        var messages = await receiver.PeekMessagesAsync(10);

        Console.WriteLine($"✅ Connection successful");
        Console.WriteLine($"  Messages in queue: {messages.Count} (peeked, not consumed)");

        await receiver.DisposeAsync();
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"❌ Connection failed: {ex.Message}");
        Environment.Exit(1);
    }
}
