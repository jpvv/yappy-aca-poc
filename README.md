# Yappy ACA POC - Azure Container Apps Proof of Concept

This repository contains a comprehensive proof of concept for comparing **persistent ACA consumers** with **event-driven ACA Jobs** for processing long-running Azure Service Bus tasks.

## Project Structure

```
Yappy.Aca.Poc.sln
├── src/
│   ├── Yappy.Contracts/          # Shared message and enum definitions
│   ├── Yappy.Processing/         # Core task processing logic (SQL, checkpoints)
│   ├── Yappy.Worker.App/         # Variant A: Persistent ACA App (BackgroundService)
│   ├── Yappy.Worker.Job/         # Variant B: Event-driven ACA Job
│   └── Yappy.Producer/           # Test producer CLI
├── tests/
│   ├── Yappy.UnitTests/
│   └── Yappy.IntegrationTests/
├── infra/
│   └── main.bicep                # Azure infrastructure as code
└── deploy/
    ├── deploy.ps1                # PowerShell deployment script
    ├── deploy.sh                 # Bash deployment script
    └── scripts/                  # Supporting scripts
```

## Quick Start

### Prerequisites

- .NET 10.0 SDK or later
- Docker
- Azure CLI with `containerapp` extension
- PowerShell 7+ (or bash for Linux)
- An Azure subscription

### Installation

1. **Register Azure providers:**
   ```powershell
   foreach ($ns in "Microsoft.App", "Microsoft.OperationalInsights", "Microsoft.ServiceBus",
       "Microsoft.ContainerRegistry", "Microsoft.Sql", "Microsoft.Storage",
       "Microsoft.KeyVault", "Microsoft.AppConfiguration") {
       az provider register --namespace $ns --no-wait
   }
   ```

2. **Build the solution:**
   ```powershell
   dotnet restore Yappy.Aca.Poc.sln
   dotnet build -c Release
   dotnet test -c Release --no-build
   ```

3. **Deploy infrastructure to Azure:**
   ```powershell
   # Set your Azure subscription
   $subscriptionId = "your-subscription-id"
   $resourceGroup = "rg-yappypoc"
   $location = "eastus"
   
   # Run the deployment script
   .\deploy\deploy.ps1 -SubscriptionId $subscriptionId -ResourceGroup $resourceGroup -Location $location
   ```

## Architecture

### Variant A: Persistent ACA App
- .NET `BackgroundService` with `ServiceBusProcessor`
- Keeps container running continuously
- Reuses connections for throughput
- On SIGTERM: stops receiving new messages, checkpoints, drains
- Multi-message concurrency (configurable 1-5)
- **Benefits:** Connection reuse, faster message processing
- **Challenges:** Graceful shutdown during scale-in, state management

### Variant B: Event-Driven ACA Job
- Stateless execution: one message per execution
- Each execution processes one message and exits
- Automatic scaling based on queue length
- **Benefits:** Simpler state machine, inherent fault isolation
- **Challenges:** Startup overhead, cannot reuse connections

## Key Features

### Fault Tolerance & Resilience
- SQL-based task claiming with idempotency
- Checkpointing after each safe step
- Lock-loss detection and duplicate prevention
- Service Bus Peek-Lock with configurable redelivery (max 5)
- Dead-letter queue for poison messages

### Monitoring & Observability
- Application Insights with structured logging
- Log Analytics workspace for container and system events
- Event tracking: Received, Claimed, Checkpoint, SigTerm, Completed, Failed
- KQL queries for interrupted/resumed task analysis

### Infrastructure
- **Network:** VNet-integrated ACA with private endpoints
- **Storage:** Azure SQL for state, Azure Files SMB for output
- **Security:** Managed identities, RBAC, Key Vault for secrets
- **Cost:** Automatic scaling, infrastructure as code

## Running Tests

The solution includes comprehensive test scenarios:

| Test | Description | Verifies |
|------|-------------|----------|
| T01 | Smoke Test | Basic end-to-end flow |
| T02 | Throughput | 100 × 10s tasks, latency metrics |
| T03 | Scale-out | 20 × 30min tasks, backlog draining |
| T04-T05 | Scale-in | Busy scale-in with 30s & 180s grace |
| T07-T09 | Failure modes | Crash, lock loss, poison messages |
| T10-T11 | Outages | File contention, transient SQL/SMB errors |
| T12-T13 | Rolling updates & burst load | Deployment during work |

Run tests:
```powershell
# After deployment
.\deploy\scripts\run-tests.ps1 -ResourceGroup rg-yappypoc
```

## Configuration

### Environment Variables

**Common (both variants):**
- `ServiceBusNamespace` - Service Bus namespace name
- `QueueName` - Queue name (default: `yappy-tasks`)
- `SqlConnectionString` - SQL Server connection string
- `APPLICATIONINSIGHTS_CONNECTION_STRING` - Application Insights connection

**Variant A only:**
- `MaxConcurrentCalls` - Max concurrent message handlers (1 or 5)
- `MaxLockRenewalHours` - Lock renewal timeout

## Decision Framework

Based on POC results, choose Variant A or B:

| Finding | Recommendation |
|---------|-----------------|
| Throughput benefit from connection reuse is significant | Use Variant A (Persistent ACA App) |
| Startup overhead for jobs is prohibitive | Use Variant A (Persistent ACA App) |
| Stateless execution and simplicity are more important | Use Variant B (ACA Job) |
| No lost tasks and no duplicates required | Both variants support this with proper checkpointing |
| Zero downtime during updates required | Note: Neither guarantees this; both have trade-offs |

## Deliverables

After running the POC:

- ✅ Repeatable deployment from Bicep + pipeline
- ✅ No lost tasks, no duplicate output (verified in failure tests)
- ✅ Scale-out/scale-in/shutdown behavior timestamped in logs
- ✅ Performance metrics: throughput, latency (p50/p95), startup overhead
- ✅ Cost comparison between variants
- ✅ Architecture recommendation

## Cleanup

Remove all Azure resources:
```powershell
az group delete -n rg-yappypoc --yes --no-wait
```

## References

- [Azure Container Apps Documentation](https://learn.microsoft.com/azure/container-apps/)
- [Jobs in Azure Container Apps](https://learn.microsoft.com/azure/container-apps/jobs)
- [KEDA Scaling](https://learn.microsoft.com/azure/container-apps/scale-app)
- [Managed Identities](https://learn.microsoft.com/azure/container-apps/managed-identity)
- [Azure Service Bus Message Locks](https://learn.microsoft.com/azure/service-bus-messaging/message-transfers-locks-settlement)

## License

This is a proof of concept and reference implementation.
