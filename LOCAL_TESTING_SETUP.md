# Local Testing Setup

## Prerequisites

Your Producer and Worker both use `DefaultAzureCredential` from Azure SDK, which supports multiple authentication methods:

### Option 1: Azure CLI (Recommended for Local Development)
Login to Azure using Azure CLI:
```bash
az login
```

This opens a browser window to authenticate. Once logged in, your credentials are cached locally.

### Option 2: Service Principal (if Azure CLI doesn't work)
Export the credentials as environment variables:
```powershell
$env:AZURE_CLIENT_ID = "b1a9e1e3-4b7a-4c5a-9d3e-7f2a1b4c6d8e"
$env:AZURE_CLIENT_SECRET = "your-client-secret-here"
$env:AZURE_TENANT_ID = "your-tenant-id-here"
```

### Option 3: Connection String (Fallback)
Get the Service Bus connection string from Azure:
```bash
az servicebus namespace authorization-rule keys list \
  --resource-group rg-yappypoc \
  --namespace-name sb-yappypoc \
  --name RootManageSharedAccessKey \
  --query primaryConnectionString -o tsv
```

Then set it as an environment variable:
```powershell
$env:SERVICE_BUS_CONNECTION_STRING = "Endpoint=sb://..."
```

## Testing the System

### 1. Set Service Bus Namespace (PowerShell)
```powershell
$env:SERVICE_BUS_NAMESPACE = "sb-yappypoc"
$env:QUEUE_NAME = "yappy-tasks"
```

### 2. Health Check
```bash
dotnet run --project src/Yappy.Producer -- health
```

Expected output:
```
Checking Service Bus connection...
  Namespace: sb-yappypoc
  Queue: yappy-tasks

✅ Connection successful
  Messages in queue: 0 (peeked, not consumed)
```

### 3. Send Test Messages
```bash
dotnet run --project src/Yappy.Producer -- batch -c 10
```

This queues 10 test tasks to Service Bus.

### 4. View Worker Logs
```bash
az containerapp logs show -n ca-yappy-worker -g rg-yappypoc --tail 50 --follow
```

This shows real-time logs of the worker processing messages.

### 5. Monitor Dashboard
```bash
dotnet run --project src/Yappy.Dashboard
```

Then open: http://localhost:5000

## Troubleshooting

### "No such host is known" Error
- The `SERVICE_BUS_NAMESPACE` might be incorrect
- Try: `az servicebus namespace list -g rg-yappypoc` to see your namespace

### "Authentication failed" / "Unauthorized" Error
- Run `az login` to authenticate with Azure
- Or set the AZURE_* environment variables with service principal credentials

### "Queue not found" Error
- The queue might not exist yet
- Create it via Azure Portal or use: `az servicebus queue create -g rg-yappypoc -n yappy-tasks --namespace-name sb-yappypoc`

## Full End-to-End Test

```powershell
# 1. Set environment
$env:SERVICE_BUS_NAMESPACE = "sb-yappypoc"
$env:QUEUE_NAME = "yappy-tasks"

# 2. Check connection
dotnet run --project src/Yappy.Producer -- health

# 3. Send test messages (in one terminal)
dotnet run --project src/Yappy.Producer -- batch -c 5

# 4. Watch worker process them (in another terminal)
az containerapp logs show -n ca-yappy-worker -g rg-yappypoc --tail 30 --follow

# 5. View dashboard (in another terminal)
dotnet run --project src/Yappy.Dashboard
```

Then open http://localhost:5000 to see the dashboard.
