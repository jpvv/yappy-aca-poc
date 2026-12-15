# Getting Service Bus Connection String

You need to retrieve the Service Bus connection string from Azure to test locally.

## Method 1: From Azure Portal (Easiest)

1. Go to Azure Portal: https://portal.azure.com
2. Search for "Service Bus Namespaces"
3. Click on "sb-yappypoc"
4. In the left menu, click "Shared access policies"
5. Click "RootManageSharedAccessKey"
6. Copy the "Primary Connection String"

## Method 2: From Azure CLI (if you can login)

```bash
az servicebus namespace authorization-rule keys list \
  --resource-group rg-yappypoc \
  --namespace-name sb-yappypoc \
  --name RootManageSharedAccessKey \
  --query primaryConnectionString -o tsv
```

## Method 3: From GitHub Actions Logs

The connection string was used to deploy the worker. It should be in the format:
```
Endpoint=sb://sb-yappypoc.servicebus.windows.net/;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=...
```

## Once You Have the Connection String

**PowerShell:**
```powershell
$env:SERVICE_BUS_CONNECTION_STRING = "Endpoint=sb://sb-yappypoc.servicebus.windows.net/;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=..."
$env:QUEUE_NAME = "yappy-tasks"

# Test connection
dotnet run --project src/Yappy.Producer -- health

# Send test messages
dotnet run --project src/Yappy.Producer -- batch -c 10
```

**Bash:**
```bash
export SERVICE_BUS_CONNECTION_STRING="Endpoint=sb://sb-yappypoc.servicebus.windows.net/;..."
export QUEUE_NAME="yappy-tasks"

dotnet run --project src/Yappy.Producer -- health
dotnet run --project src/Yappy.Producer -- batch -c 10
```

## Troubleshooting

If connection fails:
1. Verify the connection string is correct (should start with "Endpoint=sb://")
2. Check that "yappy-tasks" queue exists in the namespace
3. Ensure the shared access key is not expired
