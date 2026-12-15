# Yappy ACA POC - Deployment Guide

## Overview

This guide walks through deploying the Yappy ACA POC solution to Azure Container Apps. The solution is fully configured for infrastructure-as-code deployment using Bicep and includes both persistent ACA apps and event-driven ACA jobs.

## Prerequisites Checklist

- [x] .NET 10 SDK installed
- [x] Docker Desktop installed
- [ ] Azure CLI installed (`az --version`)
- [ ] Azure CLI `containerapp` extension installed (`az extension add --name containerapp`)
- [ ] Azure subscription with owner/contributor access
- [ ] PowerShell 7+ or bash shell
- [ ] Git installed (optional, for version control)

## Step 1: Verify Installation

```powershell
# Check .NET
dotnet --version        # Should be 10.x

# Check Docker
docker --version        # Should show Docker version

# Check Azure CLI
az --version            # Should show azure-cli version

# Check containerapp extension
az containerapp env list --query "[0].name" -o tsv
```

## Step 2: Build the Solution Locally

```powershell
cd D:\ACA

# Restore and build
dotnet restore Yappy.Aca.Poc.sln
dotnet build -c Release

# Run tests (optional but recommended)
dotnet test -c Release --no-build

# Output: All projects should build successfully
# Expected: src/Yappy.Worker.App/bin/Release/net10.0/Yappy.Worker.App.dll exists
```

## Step 3: Azure Setup

```powershell
# Login to Azure
az login

# List subscriptions to find your subscription ID
az account list --query "[].{name:name, id:id}" -o table

# Set the subscription
$subscriptionId = "00000000-0000-0000-0000-000000000000"  # Your subscription ID
az account set --subscription $subscriptionId

# Verify current subscription
az account show --query name -o tsv
```

## Step 4: Register Azure Resource Providers

This is required only once per subscription:

```powershell
$providers = @(
    "Microsoft.App",
    "Microsoft.OperationalInsights",
    "Microsoft.ServiceBus",
    "Microsoft.ContainerRegistry",
    "Microsoft.Sql",
    "Microsoft.Storage",
    "Microsoft.KeyVault",
    "Microsoft.AppConfiguration"
)

foreach ($provider in $providers) {
    Write-Host "Registering $provider..." -ForegroundColor Cyan
    az provider register --namespace $provider --no-wait
}

# Check registration status (may take a few minutes)
az provider list --query "[?namespace=='Microsoft.App'].registrationState" -o tsv
```

## Step 5: Deploy Infrastructure with Bicep

```powershell
# Set deployment parameters
$resourceGroup = "rg-yappypoc"
$location = "eastus"              # Change to your preferred region
$prefix = "yappypoc"
$environment = "poc"

# Create resource group
Write-Host "Creating resource group $resourceGroup in $location..." -ForegroundColor Green
az group create -n $resourceGroup -l $location

# Deploy Bicep template
Write-Host "Deploying infrastructure..." -ForegroundColor Green
$deployOutput = az deployment group create `
    -g $resourceGroup `
    -f infra/main.bicep `
    --parameters prefix=$prefix location=$location environment=$environment `
    --query 'properties.outputs' `
    -o json | ConvertFrom-Json

# Extract and display outputs
$acrUrl = $deployOutput.containerRegistryUrl.value
$sbNamespace = $deployOutput.serviceBusNamespace.value
$sqlServer = $deployOutput.sqlServerName.value
$storageAccount = $deployOutput.storageAccountName.value

Write-Host "Deployment completed!" -ForegroundColor Green
Write-Host "ACR URL: $acrUrl"
Write-Host "Service Bus: $sbNamespace.servicebus.windows.net"
Write-Host "SQL Server: $sqlServer.database.windows.net"
Write-Host "Storage: $storageAccount"

# Save outputs for next steps
$deployOutput | ConvertTo-Json | Out-File "deploy-outputs.json"
```

## Step 6: Build and Push Docker Images

```powershell
# Extract ACR name from URL
$acrName = $acrUrl.Split('.')[0]

# Login to ACR
Write-Host "Logging in to ACR $acrName..." -ForegroundColor Green
az acr login -n $acrName

# Get git commit SHA for image tagging
$imageTag = (git rev-parse --short HEAD)
if (-not $imageTag) { $imageTag = "latest" }

Write-Host "Building Docker image with tag: $imageTag" -ForegroundColor Green

# Build the Worker.App image
docker build --platform linux/amd64 `
    -f src/Yappy.Worker.App/Dockerfile `
    -t "$acrUrl/yappy-worker-app:$imageTag" `
    -t "$acrUrl/yappy-worker-app:latest" .

# Push to ACR
Write-Host "Pushing image to ACR..." -ForegroundColor Green
docker push "$acrUrl/yappy-worker-app:$imageTag"
docker push "$acrUrl/yappy-worker-app:latest"

Write-Host "Image pushed successfully!" -ForegroundColor Green
Write-Host "Image: $acrUrl/yappy-worker-app:$imageTag"
```

## Step 7: Initialize SQL Database

```powershell
# Note: You'll need sqlcmd or Azure Data Studio to run this
# For now, we'll document the SQL schema

$sqlSchema = @"
CREATE TABLE dbo.TaskRun (
    TaskId            UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    Status            VARCHAR(20)      NOT NULL,
    Attempt           INT              NOT NULL DEFAULT 0,
    OwnerId           NVARCHAR(200)    NULL,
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
    EventType    VARCHAR(50)      NOT NULL,
    ReplicaId    NVARCHAR(200)    NULL,
    ExecutionId  NVARCHAR(200)    NULL,
    DeliveryCount INT             NULL,
    Detail       NVARCHAR(MAX)    NULL,
    TimestampUtc DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME()
);

CREATE INDEX idx_TaskRun_Status ON dbo.TaskRun(Status);
CREATE INDEX idx_TaskEvent_TaskId ON dbo.TaskEvent(TaskId);
"@

Write-Host "SQL schema to be created:" -ForegroundColor Yellow
Write-Host $sqlSchema

# Save to file for later execution
$sqlSchema | Out-File "init-sql.sql"
Write-Host "SQL schema saved to init-sql.sql"
Write-Host "Execute this script in your SQL database using Azure Data Studio or sqlcmd"
```

## Step 8: Deploy ACA App (Variant A - Persistent Consumer)

```powershell
# Load deployment outputs
$outputs = Get-Content "deploy-outputs.json" | ConvertFrom-Json
$acrUrl = $outputs.containerRegistryUrl.value
$caeName = $outputs.containerAppEnvironmentName.value
$identityId = $outputs.managedIdentityId.value
$acrName = $acrUrl.Split('.')[0]
$imageTag = "latest"

# Deploy the ACA App
Write-Host "Deploying ACA App (Persistent Consumer)..." -ForegroundColor Green

az containerapp create `
    -g $resourceGroup `
    -n ca-yappypoc-worker `
    --environment $caeName `
    --image "$acrUrl/yappy-worker-app:$imageTag" `
    --registry-server $acrUrl `
    --registry-identity $identityId `
    --user-assigned $identityId `
    --cpu 1 `
    --memory 2Gi `
    --min-replicas 1 `
    --max-replicas 5 `
    --env-vars `
        ServiceBusNamespace="$sbNamespace" `
        SqlConnectionString="Server=tcp:$sqlServer.database.windows.net,1433;Database=$sqlDbName;Encrypt=true;Authentication=Active Directory Managed Identity;" `
        QueueName="yappy-tasks" `
        MaxConcurrentCalls="1" `
    --output table

Write-Host "ACA App deployed successfully!" -ForegroundColor Green
```

## Step 9: Verify Deployment

```powershell
# Check ACA App status
az containerapp show -g $resourceGroup -n ca-yappypoc-worker `
    --query "{name: name, state: properties.runningStatus, replicas: properties.template.scale.maxReplicas}" `
    -o table

# Check Service Bus queue
az servicebus queue show -g $resourceGroup --namespace-name $sbNamespace -n yappy-tasks `
    --query "{queue: name, activeMessages: countDetails.activeMessageCount, deadLetterMessages: countDetails.deadLetterMessageCount}" `
    -o table

# Check container logs
Write-Host "Recent logs from ACA App:" -ForegroundColor Green
az containerapp logs show -n ca-yappypoc-worker -g $resourceGroup --tail 50

```

## Step 10: Run Basic Tests

```powershell
# 1. Send a test message to Service Bus
Write-Host "Sending test message..." -ForegroundColor Green

$taskId = [Guid]::NewGuid()
$message = @{
    taskId = $taskId
    durationSeconds = 10
    failureMode = "none"
    outputPath = "runs/$taskId.json"
} | ConvertTo-Json

az servicebus queue send -g $resourceGroup --namespace-name $sbNamespace -n yappy-tasks `
    --message-body $message

Write-Host "Test message sent with TaskId: $taskId" -ForegroundColor Green

# 2. Wait for processing
Write-Host "Waiting for message to be processed (10 seconds)..." -ForegroundColor Yellow
Start-Sleep -Seconds 10

# 3. Check results
Write-Host "Checking task status..." -ForegroundColor Green
# (This would require querying the SQL database directly)
```

## Troubleshooting

### Issue: "Resource provider not registered"
**Solution:** Run the provider registration step again and wait 5-10 minutes

### Issue: "Insufficient quota"
**Solution:** Check quota limits in your subscription:
```powershell
az vm list-usage --location $location -o table
```

### Issue: "Authentication failed for Container Registry"
**Solution:** Ensure your managed identity has AcrPull role:
```powershell
az role assignment list -g $resourceGroup --query "[].{role:roleDefinitionName, principal:principalName}" -o table
```

### Issue: "SQL connection failed"
**Solution:** Check if the app can reach SQL Server:
```powershell
az containerapp logs show -n ca-yappypoc-worker -g $resourceGroup --tail 100 | Select-String -Pattern "SQL|connection"
```

## Next Steps

1. **Monitor the deployment:**
   - View logs in Application Insights
   - Check container status with `az containerapp logs show`

2. **Run performance tests:**
   - Execute test scenarios (T01-T13) from the test plan
   - Collect metrics and logs

3. **Compare with Variant B (Job):**
   - Deploy the ACA Job version
   - Run same tests and compare results

4. **Document findings:**
   - Record throughput, latency, startup times
   - Determine which variant suits your use case

## Cleanup

Remove all resources when finished:

```powershell
Write-Host "Deleting resource group $resourceGroup..." -ForegroundColor Yellow
az group delete -n $resourceGroup --yes --no-wait

Write-Host "Resource group deletion initiated. This may take several minutes." -ForegroundColor Green
```

## Success Criteria

✅ Infrastructure deployed successfully  
✅ ACR images built and pushed  
✅ SQL schema created  
✅ ACA App running and receiving messages  
✅ Logs appearing in Application Insights  
✅ Tasks processed and marked complete in SQL  

## Documentation References

- Deployment outputs saved in `deploy-outputs.json`
- SQL schema saved in `init-sql.sql`
- Deployment logs in Application Insights
- System logs in Log Analytics workspace

---

**For more information, see:** [README.md](README.md) and [Yappy ACA POC Implementation Test Plan.md](Yappy%20ACA%20POC%20Implementation%20Test%20Plan.md)
