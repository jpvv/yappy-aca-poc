# Yappy Consumers | Azure Container Apps POC: Implementation and Test Plan

**Status:** Proposed proof of concept (not deployed)
**Goal:** Build, deploy, and test a .NET sample in Azure that compares **persistent ACA consumers** with **event-driven ACA Jobs** for long-running Service Bus tasks.
**Key question:** Can Yappy reuse running containers for throughput and still recover safely when ACA scales in a busy replica?

---

## 1. Requirements and acceptance criteria

| # | Requirement | How it is verified |
|---|---|---|
| R1 | Scale out automatically when Service Bus backlog grows | T02, T03, T13 |
| R2 | Persistent container processes multiple messages and reuses connections | T02 |
| R3 | Observe what happens when ACA scales in a busy replica | T04, T05 |
| R4 | Stop taking new work on SIGTERM; checkpoint unfinished work | T04, T05, T12 |
| R5 | Recover interrupted work with no lost tasks and no duplicate output | T07, T08, T09 |
| R6 | Compare with one-message-per-execution ACA Jobs | T02, T06 |
| R7 | Validate SQL, Azure Files SMB, Key Vault, App Configuration, managed identity, monitoring, optional Elasticsearch | T01, T10, T11 |

**POC passes when:**
- Deployment is repeatable from Bicep and the pipeline.
- No business task is lost and no duplicate output is committed after forced failures.
- Scale-out, scale-in, and shutdown behavior are recorded with timestamps.
- Throughput, latency, startup overhead, and cost are measured for both options.

> Neither option guarantees uninterrupted execution during every platform event. The POC measures behavior; it does not assume protection.

---

## 2. Architecture

```text
Test Producer (.NET CLI)
        |
        v
Azure Service Bus queue  <------ KEDA monitors queue length
        |                                |
        +---------------+----------------+
        |               |
        v               v
A: Persistent ACA App     B: Event-driven ACA Job
   N messages / replica      1 message / execution
   Reuses process/clients    Exits after task completes
   SIGTERM can interrupt     Replica timeout applies
        |               |
        +-------+-------+
                v
   Shared .NET processing library
     |            |             |
  Azure SQL    Azure Files    Elasticsearch (optional)
  task state   /mnt/yappy     indexed output
  checkpoints
                |
   Application Insights / Log Analytics

Crash or lock loss -> Service Bus redelivery -> resume from checkpoint / deduplicate
                               |
                     Delivery limit reached -> Dead-letter queue (DLQ)

Identity: Managed identity -> Microsoft Entra ID -> Service Bus, ACR, Key Vault, App Configuration, SQL
```

**Notes**
- KEDA only decides scaling. Workers receive and settle messages themselves.
- Run Variant A and Variant B **separately** against the same workload. Do not run both on the same queue during comparison.

### Variant A: Persistent ACA App
- .NET `BackgroundService` with `ServiceBusProcessor`.
- `AutoCompleteMessages = false`; `MaxConcurrentCalls = 1`, then 5.
- KEDA Service Bus rule: `minReplicas = 1`, `maxReplicas = 5`, `messageCount = 5` (starting values).
- On SIGTERM: stop receiving, log active task IDs, checkpoint, drain within `terminationGracePeriodSeconds` (test 30 s and 180 s).

### Variant B: Event-driven ACA Job
- KEDA starts one execution per pending message (up to the max).
- Each execution receives one message, processes it, completes it, and exits.
- Starting settings: `parallelism = 1`, `replicaCompletionCount = 1`, `replicaRetryLimit = 0`, `replicaTimeout = 7200` s, bounded max executions.

---

## 3. Azure resources

| Resource | Example name / setting | Purpose |
|---|---|---|
| Resource group | `rg-yappy-aca-poc` | Isolation, tags, budget alert, cleanup |
| Virtual network | `vnet-yappy-poc` + ACA subnet + private endpoint subnet | Private connectivity, private DNS |
| Log Analytics | `law-yappy-poc` | Container and system logs |
| Application Insights | `appi-yappy-poc` | Traces, metrics, dependencies |
| Service Bus (Standard) | `sb-yappy-poc`, queue `yappy-tasks` | Peek-Lock, `MaxDeliveryCount = 5`, DLQ |
| Container Registry | `acryappypoc<unique>` | Versioned Linux images |
| ACA environment | `cae-yappy-poc` | VNet-integrated, linked to Log Analytics |
| ACA App | `ca-yappy-worker` | Variant A, no public ingress |
| ACA Job | `caj-yappy-worker` | Variant B, event trigger |
| Azure SQL | `sql-yappy-poc` / `sqldb-yappy-poc` | Task state, checkpoints, events |
| Storage account + Azure Files | share `yappy`, mounted at `/mnt/yappy` | Shared output files |
| Key Vault | `kv-yappy-poc` | Secrets that cannot use managed identity |
| App Configuration | `appcs-yappy-poc` | Non-secret settings and test flags |
| User-assigned managed identity | `id-yappy-worker` | Worker and scaler access |
| Elasticsearch (optional) | Existing test cluster | Indexing and duplicate-write tests |

### RBAC

| Identity | Role | Scope |
|---|---|---|
| Worker identity | Azure Service Bus Data Receiver | Queue |
| Producer identity | Azure Service Bus Data Sender | Queue |
| Worker identity | AcrPull | Container registry |
| Worker identity | Key Vault Secrets User | Key Vault |
| Worker identity | App Configuration Data Reader | App Configuration |
| Worker identity | Database user (`db_datareader`, `db_datawriter`) | SQL database |
| Scaler identity | Service Bus read access for queue metrics | Namespace / queue |

### Networking and storage checks
- Confirm subnet size, private DNS zones, and outbound access before deploying workers.
- Allow SMB (port 445) from the ACA subnet to the storage private endpoint.
- Azure Files mounts in ACA commonly use the storage account key stored as an environment secret. Check current support before using identity-based mounts.
- The existing on-prem Windows SMB share is **not** mounted directly. Azure File Sync is a separate test, not part of this baseline.

---

## 4. Sample .NET solution

```text
Yappy.Aca.Poc.sln
src/
  Yappy.Contracts/          TaskMessage, TaskStatus enums
  Yappy.Processing/         TaskProcessor, SQL repository, checkpoints,
                            idempotency, file writer, telemetry
  Yappy.Worker.App/         Variant A: BackgroundService + ServiceBusProcessor
  Yappy.Worker.Job/         Variant B: receive one message, process, exit
  Yappy.Producer/           CLI: enqueue batches and failure scenarios
tests/
  Yappy.UnitTests/          State transitions, cancellation, duplicate checks
  Yappy.IntegrationTests/   Service Bus, SQL, Azure Files
infra/
  main.bicep
  modules/                  network, monitoring, servicebus, acr, sql,
                            storage, keyvault, appconfig, identity, aca-app, aca-job
deploy/
  azure-pipelines.yml
  scripts/                  provision.ps1, enqueue.ps1, collect-evidence.ps1, cleanup.ps1
```

### 4.1 Message contract

```json
{
  "taskId": "c3c5d59d-3e80-4b6e-aef9-40c0f2e3e4a1",
  "durationSeconds": 1800,
  "failureMode": "none",
  "outputPath": "runs/c3c5d59d-3e80-4b6e-aef9-40c0f2e3e4a1.json"
}
```

Test-only `failureMode` values: `none`, `throw`, `crash`, `lockloss`, `sqloutage`, `fileoutage`. Disable these outside the POC.

### 4.2 SQL schema

```sql
CREATE TABLE dbo.TaskRun (
    TaskId            UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    Status            VARCHAR(20)      NOT NULL, -- Pending, Processing, Completed, Failed
    Attempt           INT              NOT NULL DEFAULT 0,
    OwnerId           NVARCHAR(200)    NULL,     -- ReplicaId or ExecutionId
    LeaseUntilUtc     DATETIME2        NULL,
    StartedUtc        DATETIME2        NULL,
    CompletedUtc      DATETIME2        NULL,
    LastCheckpointUtc DATETIME2        NULL,
    Error             NVARCHAR(MAX)    NULL
);

CREATE TABLE dbo.TaskCheckpoint (
    TaskId         UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    Step           INT              NOT NULL,
    CheckpointData NVARCHAR(MAX)    NULL,
    UpdatedUtc     DATETIME2        NOT NULL
);

CREATE TABLE dbo.TaskEvent (
    Id           BIGINT IDENTITY PRIMARY KEY,
    TaskId       UNIQUEIDENTIFIER NOT NULL,
    EventType    VARCHAR(50)      NOT NULL, -- Received, Claimed, Checkpoint, SigTerm, Completed, Failed
    ReplicaId    NVARCHAR(200)    NULL,
    ExecutionId  NVARCHAR(200)    NULL,
    DeliveryCount INT             NULL,
    Detail       NVARCHAR(MAX)    NULL,
    TimestampUtc DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME()
);
```

### 4.3 Processing flow (shared by both variants)

1. Receive message (Peek-Lock).
2. Claim the task in SQL in one statement: skip if `Completed`; take ownership if `Pending` or lease expired.
3. Load the last checkpoint, if any, and continue from that step.
4. Process in steps (for example, 10-second chunks). Save a checkpoint after each safe step.
5. Write output to a temporary task-specific file, then rename to the final path.
6. Mark the task `Completed` in SQL.
7. Complete the Service Bus message.
8. Variant B only: exit the process with code 0.

If the process stops between step 6 and step 7, the message is redelivered. Step 2 sees `Completed` and completes the message without repeating work.

### 4.4 Variant A: worker skeleton

```csharp
public sealed class ConsumerWorker : BackgroundService
{
    private readonly ServiceBusProcessor _processor;
    private readonly TaskProcessor _taskProcessor;
    private readonly ILogger<ConsumerWorker> _logger;

    public ConsumerWorker(ServiceBusClient client, TaskProcessor taskProcessor,
                          IOptions<WorkerOptions> options, ILogger<ConsumerWorker> logger)
    {
        _taskProcessor = taskProcessor;
        _logger = logger;
        _processor = client.CreateProcessor(options.Value.QueueName, new ServiceBusProcessorOptions
        {
            AutoCompleteMessages = false,
            MaxConcurrentCalls = options.Value.MaxConcurrentCalls,          // 1, then 5
            MaxAutoLockRenewalDuration = TimeSpan.FromHours(options.Value.MaxLockRenewalHours)
        });
        _processor.ProcessMessageAsync += OnMessageAsync;
        _processor.ProcessErrorAsync += OnErrorAsync;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _processor.StartProcessingAsync(stoppingToken);
        try { await Task.Delay(Timeout.Infinite, stoppingToken); }
        catch (OperationCanceledException) { /* SIGTERM received */ }

        _logger.LogWarning("Shutdown requested at {Utc}. Stopping intake.", DateTime.UtcNow);
        await _processor.StopProcessingAsync();   // waits for in-flight handlers
    }

    private async Task OnMessageAsync(ProcessMessageEventArgs args)
    {
        var result = await _taskProcessor.ProcessAsync(args.Message, args.CancellationToken);
        if (result == ProcessResult.Completed || result == ProcessResult.AlreadyCompleted)
            await args.CompleteMessageAsync(args.Message);
        // Interrupted: checkpoint saved; do not complete; message is redelivered later.
    }

    private Task OnErrorAsync(ProcessErrorEventArgs args)
    {
        _logger.LogError(args.Exception, "Service Bus error: {Source}", args.ErrorSource);
        return Task.CompletedTask;
    }
}
```

`Program.cs` sets `HostOptions.ShutdownTimeout` slightly below the ACA grace period so the app can finish checkpointing before SIGKILL.

### 4.5 Variant B: job entry point

```csharp
await using var client = new ServiceBusClient(fqdn, new DefaultAzureCredential());
await using var receiver = client.CreateReceiver(queueName);

var message = await receiver.ReceiveMessageAsync(TimeSpan.FromSeconds(30));
if (message is null) return 0;                    // nothing to do

using var renewCts = new CancellationTokenSource();
var renewTask = RenewLockLoopAsync(receiver, message, renewCts.Token);

var result = await taskProcessor.ProcessAsync(message, shutdownToken);
renewCts.Cancel();

if (result is ProcessResult.Completed or ProcessResult.AlreadyCompleted)
{
    await receiver.CompleteMessageAsync(message);
    return 0;
}
return 1;                                         // message is redelivered later
```

`RenewLockLoopAsync` calls `RenewMessageLockAsync` at about half the queue lock duration.

---

## 5. Build and deployment steps

### Phase 0: Prerequisites
1. Choose subscription, region, name prefix, test budget, and test window.
2. Check quotas, subnet sizes, and permission to create role assignments.
3. Install .NET 8 SDK, Docker, Azure CLI, the `containerapp` extension, and Bicep.
4. Register resource providers:

```bash
for ns in Microsoft.App Microsoft.OperationalInsights Microsoft.ServiceBus \
          Microsoft.ContainerRegistry Microsoft.Sql Microsoft.Storage \
          Microsoft.KeyVault Microsoft.AppConfiguration; do
  az provider register --namespace $ns
done
```

### Phase 1: Infrastructure (Bicep)

```bash
az group create -n rg-yappy-aca-poc -l <region>
az deployment group create -g rg-yappy-aca-poc \
  -f infra/main.bicep -p prefix=yappypoc environment=poc
```

Deployment order inside `main.bicep`:
1. Network, private DNS, Log Analytics, Application Insights.
2. Service Bus, ACR, SQL, Storage + file share, Key Vault, App Configuration.
3. Managed identity and role assignments.
4. ACA environment and Azure Files storage link.
5. ACA App and ACA Job (after the image is pushed).

Verify: DNS resolves to private IPs, identity can read the queue, SQL connects, `/mnt/yappy` is writable, Key Vault and App Configuration are readable.

### Phase 2: Build and test

```bash
dotnet restore
dotnet build -c Release
dotnet test -c Release

TAG=$(git rev-parse --short HEAD)
az acr login -n acryappypoc<unique>
docker build --platform linux/amd64 -f src/Yappy.Worker.App/Dockerfile -t acryappypoc<unique>.azurecr.io/yappy-worker-app:$TAG .
docker build --platform linux/amd64 -f src/Yappy.Worker.Job/Dockerfile -t acryappypoc<unique>.azurecr.io/yappy-worker-job:$TAG .
docker push acryappypoc<unique>.azurecr.io/yappy-worker-app:$TAG
docker push acryappypoc<unique>.azurecr.io/yappy-worker-job:$TAG
```

### Phase 3: Deploy Variant A (persistent ACA App)

```bash
az containerapp create -g rg-yappy-aca-poc -n ca-yappy-worker \
  --environment cae-yappy-poc \
  --image acryappypoc<unique>.azurecr.io/yappy-worker-app:$TAG \
  --registry-server acryappypoc<unique>.azurecr.io --registry-identity <identity-resource-id> \
  --user-assigned <identity-resource-id> \
  --cpu 1 --memory 2Gi \
  --min-replicas 1 --max-replicas 5 \
  --scale-rule-name sb-queue --scale-rule-type azure-servicebus \
  --scale-rule-metadata queueName=yappy-tasks namespace=sb-yappy-poc messageCount=5 \
  --scale-rule-identity <identity-resource-id>
```

Then set `terminationGracePeriodSeconds` (30, later 180) in the app template through Bicep or YAML, and add the `/mnt/yappy` volume mount.

### Phase 4: Deploy Variant B (event-driven ACA Job)

```bash
az containerapp job create -g rg-yappy-aca-poc -n caj-yappy-worker \
  --environment cae-yappy-poc \
  --trigger-type Event \
  --replica-timeout 7200 --replica-retry-limit 0 \
  --replica-completion-count 1 --parallelism 1 \
  --min-executions 0 --max-executions 10 \
  --image acryappypoc<unique>.azurecr.io/yappy-worker-job:$TAG \
  --registry-server acryappypoc<unique>.azurecr.io --registry-identity <identity-resource-id> \
  --mi-user-assigned <identity-resource-id> \
  --cpu 1 --memory 2Gi \
  --scale-rule-name sb-queue --scale-rule-type azure-servicebus \
  --scale-rule-metadata queueName=yappy-tasks namespace=sb-yappy-poc messageCount=1 \
  --scale-rule-identity <identity-resource-id>
```

Before testing one variant, scale the other to zero or point it at a separate queue.

### Phase 5: Azure DevOps pipeline

```text
Validate -> Build & Unit Test -> Docker Build -> Push to ACR
        -> Deploy Bicep -> Deploy ACA App / Job -> Smoke Test -> Publish Evidence
```

- Use a service connection with workload identity federation.
- Tag images with the commit SHA.
- Require manual approval for infrastructure changes and cleanup.

---

## 6. Test matrix

| ID | Test | Steps | Pass criteria / evidence |
|---|---|---|---|
| T01 | Smoke test | Send one 10-second task to each variant | SQL `Completed`, message settled, file exists, trace correlated |
| T02 | Short-task throughput | 100 × 10-second tasks; concurrency 1, then 5 | Messages/min, p50/p95 latency, startup overhead per variant |
| T03 | Long-task scale-out | 20 × 30-minute tasks; max 5 replicas/executions | Replica/execution count over time, backlog drain time |
| T04 | Busy scale-in (App) | Start 30-minute tasks, stop sending, wait for scale-in | SIGTERM time, task state, time to kill, recovery on redelivery |
| T05 | Grace period comparison | Repeat T04 with 30 s and 180 s grace | Actual drain time, checkpoint saved, no lost task |
| T06 | Busy job while queue empties (Job) | Start 30-minute task, leave queue empty | Execution continues and exits on completion |
| T07 | Crash mid-task | `failureMode=crash` at 50% | Redelivery, resume from checkpoint, one final output |
| T08 | Lock loss | `failureMode=lockloss` | Second delivery handled; no duplicate SQL row or file |
| T09 | Poison message | `failureMode=throw` every time | Message in DLQ after 5 deliveries; replay steps documented |
| T10 | File concurrency | Parallel writes to unique and same paths | No silent corruption; collisions detected |
| T11 | Dependency outage | Block SQL, then SMB, temporarily | Errors logged, retries succeed after recovery |
| T12 | Revision deploy during work | Deploy new image while tasks run | Shutdown logged, unfinished tasks resume |
| T13 | Burst and idle | 500 messages after idle period | Scale-out latency, max concurrency, scale-down timing |

**Record for every test:** TaskId, MessageId, DeliveryCount, ReplicaId, ExecutionId, enqueue time, start time, SIGTERM time, last checkpoint, completion time, SQL status, output file hash.

Run each benchmark at least three times. Report cold-start and warm runs separately.

---

## 7. Monitoring

**Dashboard (Application Insights / Azure Workbook)**
- Service Bus: active, locked, and dead-lettered messages.
- ACA App: replica count over time.
- ACA Job: running, succeeded, and failed executions.
- Tasks: started, completed, interrupted, resumed, duration histogram.
- Errors: lock-renewal failures, SQL/SMB errors, SIGTERM events.

**Sample KQL: interrupted and resumed tasks**

```kusto
traces
| where customDimensions.EventType in ("SigTerm", "Checkpoint", "Completed")
| extend TaskId = tostring(customDimensions.TaskId),
         ReplicaId = tostring(customDimensions.ReplicaId),
         EventType = tostring(customDimensions.EventType)
| summarize Events = make_list(pack("type", EventType, "time", timestamp, "replica", ReplicaId))
          by TaskId
| order by TaskId asc
```

**Sample KQL: ACA system events (scale-in, termination)**

```kusto
ContainerAppSystemLogs_CL
| where ContainerAppName_s in ("ca-yappy-worker", "caj-yappy-worker")
| project TimeGenerated, ContainerAppName_s, Reason_s, Log_s
| order by TimeGenerated desc
```

---

## 8. Decision gates

| Gate | Pass condition |
|---|---|
| Correctness | No lost tasks and no duplicate committed output in T07–T09 |
| Scaling | Clear scale-out under backlog within configured limits |
| Busy scale-in | T04/T05 behavior recorded; all interrupted tasks resume |
| Performance | Container reuse benefit and Job startup overhead quantified |
| Security | Managed identity, secrets, and private connectivity verified |
| Operations | Repeatable deployment, dashboard, DLQ replay, cleanup |

**How to decide**

| Finding | Recommendation |
|---|---|
| Tasks resume safely after interruption and throughput matters | Persistent ACA App |
| Restarting long tasks is costly and startup overhead is acceptable | ACA Jobs |
| Tasks must never be interrupted | Record as an open gap; neither option guarantees this |

---

## 9. Risks and limits

| Risk | Impact | Mitigation in POC |
|---|---|---|
| ACA App scale-in while busy | Long task stopped after grace period | Checkpoints, redelivery, idempotency |
| Grace period is bounded | Multi-hour drain is not possible | Measure real drain time; do not rely on it |
| Service Bus lock loss | Duplicate delivery | SQL claim and completed-status check |
| KEDA scales on queue length only | Not aware of busy tasks | Test and document behavior |
| Job startup overhead | Slower for short tasks | Measure in T02 |
| Azure Files contention | Slow or conflicting writes | Unique paths, temp-then-rename, T10 |
| Cost drift during tests | Budget overrun | Budget alert, cleanup script |

**Out of scope:** Azure File Sync, on-prem SMB migration, production deployment, AKS comparison.

---

## 10. Schedule and deliverables

| Day | Work | Output |
|---|---|---|
| 1 | Prerequisites and Bicep infrastructure | Deployed resources and inventory |
| 2–3 | .NET processor, App, Job, producer, tests | Source code and container images |
| 4 | ACA deployment, identity, connectivity | Passing smoke test (T01) |
| 5–6 | Scaling, shutdown, failure, performance tests | Logs, metrics, benchmark results |
| 7 | Cost review and findings | Decision record and cleanup |

This schedule is an estimate.

**Deliverables**
- Git repository with source, Dockerfiles, Bicep, and pipeline.
- Producer CLI with failure scenarios.
- Test evidence: logs, KQL results, metrics, benchmark table.
- Comparison report and architecture recommendation.
- Cleanup script.

### Cleanup

```bash
az group delete -n rg-yappy-aca-poc --yes --no-wait
```

---

## 11. References

- [Jobs in Azure Container Apps](https://learn.microsoft.com/azure/container-apps/jobs)
- [Event-driven jobs tutorial](https://learn.microsoft.com/azure/container-apps/tutorial-event-driven-jobs)
- [Scaling in Azure Container Apps](https://learn.microsoft.com/azure/container-apps/scale-app)
- [Managed identities in Azure Container Apps](https://learn.microsoft.com/azure/container-apps/managed-identity)
- [Azure Files volume mounts in Azure Container Apps](https://learn.microsoft.com/azure/container-apps/storage-mounts-azure-files)
- [Azure Service Bus message locks and settlement](https://learn.microsoft.com/azure/service-bus-messaging/message-transfers-locks-settlement)
