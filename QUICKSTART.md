# Yappy ACA POC - Quick Start Guide

## 🚀 5-Minute Overview

The **Yappy** project is a proof-of-concept for processing long-running tasks on Azure Container Apps using Azure Service Bus as the message queue.

**Two Processing Patterns**:
1. **Persistent Consumer** (Variant A): One container processes many messages → better throughput
2. **Event-Driven Worker** (Variant B): One message per execution → simpler isolation

---

## 📦 What's Included

| Component | Purpose | Location |
|-----------|---------|----------|
| **Producer** | CLI tool to enqueue test messages | `src/Yappy.Producer/` |
| **Worker App** | Persistent consumer service (Variant A) | `src/Yappy.Worker.App/` |
| **Worker Job** | Event-driven execution (Variant B) | `src/Yappy.Worker.Job/` |
| **Dashboard** | Real-time task monitoring web UI | `src/Yappy.Dashboard/` |
| **Processing Library** | Shared task processing logic | `src/Yappy.Processing/` |
| **Infrastructure** | Bicep templates for Azure deployment | `infra/` |

---

## 🏃 Get Started (Local)

### 1. Build the Solution
```bash
cd D:\ACA
dotnet restore
dotnet build -c Release
```

### 2. Configure Database

Edit `src/Yappy.Producer/appsettings.json`:
```json
{
  "ConnectionStrings": {
    "SqlConnection": "Server=localhost;Database=yappy;Trusted_Connection=true;TrustServerCertificate=true;"
  }
}
```

### 3. Run Tests
```bash
dotnet test -c Release
```

### 4. Start Producer (Send Messages)
```bash
cd src/Yappy.Producer
dotnet run -- send -t "my-task" -d 60              # Send one task
dotnet run -- batch -c 10 --delay 100              # Send 10 messages
dotnet run -- stress -d 30 --throughput 5          # Stress test: 5 msgs/sec for 30s
dotnet run -- health                               # Check Service Bus connection
```

### 5. Start Worker (Process Messages)
```bash
cd src/Yappy.Worker.App
dotnet run  # Requires SQL + Service Bus connection
```

### 6. View Dashboard (Optional)
```bash
cd src/Yappy.Dashboard
dotnet run
# Then open: https://localhost:5001/tasks
```

---

## 🌩️ Deploy to Azure

### Prerequisites
- Azure CLI: `az --version`
- .NET 10.0 SDK: `dotnet --version`
- Docker: `docker --version`
- Logged into Azure: `az account show`

### 1. Deploy Infrastructure (Bicep)

```powershell
cd D:\ACA

$subscriptionId = "YOUR_SUBSCRIPTION_ID"
$resourceGroup = "rg-yappypoc"
$location = "eastus"
$prefix = "yappypoc"

# Set subscription
az account set --subscription $subscriptionId

# Create resource group
az group create -n $resourceGroup -l $location

# Deploy with Bicep
az deployment group create `
    -g $resourceGroup `
    -f infra/main.bicep `
    --parameters prefix=$prefix location=$location

Write-Host "✅ Infrastructure deployed!"
```

**Resources Created**:
- ✅ Virtual Network (VNet)
- ✅ Log Analytics Workspace
- ✅ Application Insights
- ✅ Azure Service Bus queue
- ✅ Container Registry (ACR)
- ✅ Azure SQL Database
- ✅ Storage Account
- ✅ Key Vault
- ✅ Managed Identity
- ✅ ACA Environment

### 2. Build & Push Docker Images

```powershell
# Log in to container registry
az acr login -n acryappypoc

# Build Worker App image
docker build --platform linux/amd64 `
    -f src/Yappy.Worker.App/Dockerfile `
    -t acryappypoc.azurecr.io/yappy-worker-app:latest .

# Push to ACR
docker push acryappypoc.azurecr.io/yappy-worker-app:latest

Write-Host "✅ Image pushed!"
```

### 3. Deploy Worker App to ACA

```bash
az containerapp create \
    --resource-group rg-yappypoc \
    --name ca-yappy-worker \
    --environment cae-yappypoc \
    --image acryappypoc.azurecr.io/yappy-worker-app:latest \
    --ingress none \
    --cpu 0.5 --memory 1Gi \
    --min-replicas 1 --max-replicas 5 \
    --env-vars \
        ServiceBusNamespace=sb-yappypoc \
        QueueName=yappy-tasks \
        MaxConcurrentCalls=1
```

### 4. Send Test Messages

```bash
# Set environment variables
export SERVICE_BUS_NAMESPACE="sb-yappypoc"
export QUEUE_NAME="yappy-tasks"

# Send messages
cd src/Yappy.Producer
dotnet run -- batch -c 10 --delay 100
```

### 5. Monitor Processing

```bash
# View container logs
az containerapp logs show -n ca-yappy-worker -g rg-yappypoc --tail 50

# Check queue depth
az servicebus queue show -n yappy-tasks -g rg-yappypoc --namespace-name sb-yappypoc

# View Application Insights
az monitor app-insights component show -n appi-yappypoc -g rg-yappypoc
```

---

## 📊 Dashboard Features

**URL**: `https://localhost:5001/tasks` (local) or `https://your-app-url/tasks` (Azure)

### Statistics Cards
- 📊 **Total**: All tasks processed
- ⏳ **Queued**: Waiting to be claimed
- ⚙️ **Processing**: Currently running
- ✅ **Completed**: Finished successfully
- ❌ **Failed**: Encountered errors

### Task List
- Task ID, Status, Owner, Attempt, Start/End times, Duration
- Error details with hover tooltip
- "Details" button for full task history

### Task Details Modal
- Full task ID and metadata
- Event timeline showing:
  - Received
  - Claimed
  - Checkpoints saved
  - Completed/Failed
- Associated replica/execution ID
- Delivery count (Service Bus retries)

---

## 🔄 Processing Flow

```
1. Message Received
   ↓ (Peek-Lock)
2. Claim Task
   ↓ (Exclusive ownership in SQL)
3. Load Checkpoint
   ↓ (Resume from last safe step)
4. Process in Steps
   ↓ (Simulate work with delays)
5. Checkpoint After Step
   ↓ (Save progress)
6. Write Output
   ↓ (Save to file/storage)
7. Mark Complete
   ↓ (Update SQL status)
8. Complete Message
   ↓ (Acknowledge in Service Bus)
9. Variant B Only: Exit
```

---

## 🛠️ Common Commands

### Local Development
```bash
# Build solution
dotnet build -c Release

# Run tests
dotnet test

# Run producer
dotnet run --project src/Yappy.Producer -- send -t "task-1" -d 60

# Run worker
dotnet run --project src/Yappy.Worker.App

# Run dashboard
dotnet run --project src/Yappy.Dashboard
```

### Azure Management
```bash
# Check resources
az resource list -g rg-yappypoc --output table

# View container logs
az containerapp logs show -n ca-yappy-worker -g rg-yappypoc

# Check Service Bus
az servicebus queue show -n yappy-tasks -g rg-yappypoc --namespace-name sb-yappypoc

# Delete all resources
az group delete -n rg-yappypoc --yes --no-wait
```

---

## 📁 Key Files

| File | Purpose |
|------|---------|
| `Yappy.Aca.Poc.sln` | Solution file |
| `src/Yappy.Producer/Program.cs` | Message producer CLI |
| `src/Yappy.Worker.App/ConsumerWorker.cs` | Persistent consumer |
| `src/Yappy.Processing/TaskProcessor.cs` | Core processing logic |
| `src/Yappy.Dashboard/Components/Pages/Tasks.razor` | Dashboard UI |
| `infra/main.bicep` | Azure infrastructure |
| `IMPLEMENTATION_SUMMARY.md` | Full architecture docs |
| `DEPLOYMENT_GUIDE.md` | Step-by-step deployment |
| `DEPLOYMENT_STATUS.md` | Current status and troubleshooting |

---

## 🚨 Troubleshooting

### "Build Failed"
```bash
# Clean and rebuild
dotnet clean
dotnet restore
dotnet build -c Release -v diagnostic
```

### "Docker Daemon Not Running"
- Start Docker Desktop on Windows
- Or use: `wsl.exe -d Docker-Desktop`

### "Service Bus Connection Failed"
```bash
# Check connection
dotnet run --project src/Yappy.Producer -- health

# Verify credentials in appsettings.json
# Check firewall rules (if on-prem)
```

### "Dashboard Not Loading"
```bash
# Check database connection
# Verify table schemas exist
# View console error log

# If needed, manually create tables:
dotnet run --project src/Yappy.Processing -- create-tables
```

### "Messages Not Processing"
1. Check Worker App is running: `az containerapp show -n ca-yappy-worker -g rg-yappypoc`
2. View logs: `az containerapp logs show -n ca-yappy-worker -g rg-yappypoc --tail 100`
3. Verify queue has messages: `az servicebus queue show -n yappy-tasks -g rg-yappypoc --namespace-name sb-yappypoc`

---

## 📚 Additional Resources

- **Azure Container Apps**: https://learn.microsoft.com/azure/container-apps/
- **KEDA Autoscaling**: https://keda.sh/
- **Azure Service Bus**: https://learn.microsoft.com/azure/service-bus-messaging/
- **Bicep Language**: https://learn.microsoft.com/azure/azure-resource-manager/bicep/
- **Blazor Documentation**: https://learn.microsoft.com/aspnet/core/blazor/

---

## ✅ Success Checklist

- [ ] Solution builds successfully
- [ ] Tests pass locally
- [ ] Producer sends messages
- [ ] Worker processes messages
- [ ] Dashboard shows task status
- [ ] Infrastructure deploys to Azure
- [ ] Docker images build and push
- [ ] ACA App receives and processes messages
- [ ] Scale-out observed with queue depth
- [ ] No messages lost or duplicated

---

## 🎯 Next Steps

1. **Explore the Code**
   - Review `src/Yappy.Processing/TaskProcessor.cs` - core logic
   - Check `src/Yappy.Worker.App/ConsumerWorker.cs` - message handling
   - Look at `src/Yappy.Dashboard/Components/Pages/Tasks.razor` - UI

2. **Run Locally**
   - Follow "Get Started (Local)" section above

3. **Deploy to Azure**
   - Follow "Deploy to Azure" section above

4. **Monitor & Tune**
   - Adjust `MaxConcurrentCalls` in Worker App (1 vs 5)
   - Monitor KEDA scaling behavior
   - Analyze throughput and latency

5. **Extend & Customize**
   - Add custom task logic
   - Implement different failure modes
   - Create additional dashboards/reports

---

**Happy deploying! 🚀**

For detailed documentation, see [IMPLEMENTATION_SUMMARY.md](./IMPLEMENTATION_SUMMARY.md)
