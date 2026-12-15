# Yappy ACA POC - Deployment Checklist

## Pre-Deployment Verification

### Local Environment
- [ ] .NET 10 SDK installed: `dotnet --version`
- [ ] Docker Desktop running: `docker --version`
- [ ] Azure CLI installed: `az --version`
- [ ] Container App extension: `az extension list | grep containerapp`
- [ ] Git installed (optional): `git --version`
- [ ] Working in D:\ACA directory

### Azure Setup
- [ ] Logged in to Azure: `az login`
- [ ] Correct subscription selected: `az account show`
- [ ] Subscription has sufficient quota
- [ ] User has owner/contributor role

### Solution Status
- [ ] Solution builds locally: `dotnet build -c Release`
- [ ] No compilation errors
- [ ] All 7 projects build successfully

---

## Build Verification

```powershell
cd D:\ACA

# Run these commands and verify output
dotnet restore Yappy.Aca.Poc.sln         # Should complete with 0 errors
dotnet build -c Release                  # Should show "Build succeeded"
dotnet test -c Release --no-build        # Optional: runs any tests

# Verify artifacts exist
dir src\Yappy.Worker.App\bin\Release\net10.0\Yappy.Worker.App.dll
dir src\Yappy.Worker.App\Dockerfile
```

---

## Azure Deployment Steps

### Step 1: Register Providers
```powershell
$subscription_id = "YOUR-SUBSCRIPTION-ID"
az account set --subscription $subscription_id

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
    az provider register --namespace $provider --no-wait
}

# Wait 5-10 minutes for registration, then verify:
az provider list --query "[?namespace=='Microsoft.App'].registrationState" -o tsv
```

**Checklist:**
- [ ] All 8 providers registered
- [ ] All have state "Registered"

### Step 2: Deploy Infrastructure
```powershell
$resourceGroup = "rg-yappypoc"
$location = "eastus"
$prefix = "yappypoc"
$environment = "poc"

# Create resource group
az group create -n $resourceGroup -l $location

# Deploy Bicep
$deployOutput = az deployment group create `
    -g $resourceGroup `
    -f infra/main.bicep `
    --parameters prefix=$prefix location=$location environment=$environment `
    --query 'properties.outputs' `
    -o json | ConvertFrom-Json

# Save outputs
$deployOutput | ConvertTo-Json | Out-File "deploy-outputs.json"
```

**Checklist:**
- [ ] Resource group created
- [ ] Bicep deployment succeeded
- [ ] deploy-outputs.json file created
- [ ] Check Azure Portal for resource group

**Key Resources to Verify:**
- [ ] Container Registry: `acryappypoc<unique>.azurecr.io`
- [ ] Service Bus: `sb-yappypoc`
- [ ] SQL Server: `sql-yappypoc`
- [ ] Storage Account: `st<unique>`
- [ ] Log Analytics: `law-yappypoc`
- [ ] Container Apps Environment: `cae-yappypoc`

### Step 3: Build & Push Docker Image
```powershell
$outputs = Get-Content "deploy-outputs.json" | ConvertFrom-Json
$acrUrl = $outputs.containerRegistryUrl.value
$acrName = $acrUrl.Split('.')[0]

# Login to ACR
az acr login -n $acrName

# Get image tag
$imageTag = (git rev-parse --short HEAD) -or "latest"

# Build
docker build --platform linux/amd64 `
    -f src/Yappy.Worker.App/Dockerfile `
    -t "$acrUrl/yappy-worker-app:$imageTag" `
    -t "$acrUrl/yappy-worker-app:latest" .

# Push
docker push "$acrUrl/yappy-worker-app:$imageTag"
docker push "$acrUrl/yappy-worker-app:latest"
```

**Checklist:**
- [ ] Docker build successful
- [ ] Images pushed to ACR
- [ ] ACR repository contains `yappy-worker-app`
- [ ] Image tags: `latest` and commit SHA

### Step 4: Initialize SQL Database
```powershell
# Option 1: Using Azure Data Studio GUI
# - Connect to sql-yappypoc.database.windows.net
# - Run init-sql.sql

# Option 2: Using PowerShell with sqlcmd
# (Requires sqlcmd tool installed)

$sqlServer = $outputs.sqlServerName.value
$sqlDb = $outputs.sqlDatabaseName.value
$resourceGroup = "rg-yappypoc"

# Get the SQL admin password from Key Vault (if stored)
# Then run:
# sqlcmd -S $sqlServer.database.windows.net -d $sqlDb -U sqladmin -P PASSWORD -i init-sql.sql
```

**Checklist:**
- [ ] SQL database initialized
- [ ] Tables created: TaskRun, TaskCheckpoint, TaskEvent
- [ ] Indexes created
- [ ] No SQL errors in deployment logs

### Step 5: Deploy ACA App
```powershell
$outputs = Get-Content "deploy-outputs.json" | ConvertFrom-Json
$acrUrl = $outputs.containerRegistryUrl.value
$caeName = $outputs.containerAppEnvironmentName.value
$identityId = $outputs.managedIdentityId.value
$sbNamespace = $outputs.serviceBusNamespace.value
$sqlServer = $outputs.sqlServerName.value
$sqlDb = $outputs.sqlDatabaseName.value

az containerapp create `
    -g $resourceGroup `
    -n ca-yappypoc-worker `
    --environment $caeName `
    --image "$acrUrl/yappy-worker-app:latest" `
    --registry-server $acrUrl `
    --registry-identity $identityId `
    --user-assigned $identityId `
    --cpu 1 `
    --memory 2Gi `
    --min-replicas 1 `
    --max-replicas 5 `
    --env-vars `
        ServiceBusNamespace="$sbNamespace" `
        SqlConnectionString="Server=tcp:$sqlServer.database.windows.net,1433;Database=$sqlDb;Encrypt=true;Authentication=Active Directory Managed Identity;" `
        QueueName="yappy-tasks" `
        MaxConcurrentCalls="1" `
    --output table
```

**Checklist:**
- [ ] ACA App created successfully
- [ ] Min replicas: 1, Max replicas: 5
- [ ] Image pulled and deployed
- [ ] App in "Running" state

---

## Post-Deployment Verification

### Check ACA App Status
```powershell
az containerapp show -g $resourceGroup -n ca-yappypoc-worker `
    --query "{status: properties.runningStatus, replicas: properties.template.scale.maxReplicas}" `
    -o table

# Should show:
# Status: Running
# Replicas: 5
```

**Checklist:**
- [ ] App status is "Running"
- [ ] At least 1 replica active

### Check Service Bus Queue
```powershell
az servicebus queue show -g $resourceGroup --namespace-name $sbNamespace -n yappy-tasks `
    --query "{queue: name, activeCount: countDetails.activeMessageCount}" `
    -o table
```

**Checklist:**
- [ ] Queue exists
- [ ] No errors in Service Bus

### Check Application Insights
```powershell
$appiName = $outputs.appInsightsInstrumentationKey.value

az monitor app-insights component show -g $resourceGroup --app $appiName `
    -o table
```

**Checklist:**
- [ ] Application Insights instrumentation key obtained
- [ ] Portal shows no errors

### View Container Logs
```powershell
# Get recent logs (may take 1-2 minutes to appear)
az containerapp logs show -n ca-yappypoc-worker -g $resourceGroup --tail 50

# Should show:
# "ConsumerWorker starting at..."
# "Starting to listen for messages..."
```

**Checklist:**
- [ ] Logs appear in terminal
- [ ] No startup errors
- [ ] Consumer is listening for messages

---

## Test Message Verification

### Send Test Message
```powershell
$taskId = [Guid]::NewGuid()
$message = @{
    taskId = $taskId.ToString()
    durationSeconds = 10
    failureMode = "none"
    outputPath = "runs/$($taskId).json"
} | ConvertTo-Json

az servicebus queue send `
    -g $resourceGroup `
    --namespace-name $sbNamespace `
    -n yappy-tasks `
    --message-body $message

Write-Host "Sent test message with TaskId: $taskId"
```

**Checklist:**
- [ ] Message sent successfully
- [ ] TaskId noted for tracking

### Verify Processing
```powershell
# Wait 15 seconds for processing
Start-Sleep -Seconds 15

# Check logs
az containerapp logs show -n ca-yappypoc-worker -g $resourceGroup --tail 20

# Check Service Bus queue (should be empty)
az servicebus queue show -g $resourceGroup --namespace-name $sbNamespace -n yappy-tasks `
    --query "countDetails.activeMessageCount" -o tsv

# Check Application Insights (via Portal)
# Look for custom events with TaskId
```

**Checklist:**
- [ ] Message processed
- [ ] Task completed in logs
- [ ] Queue is empty (message completed)
- [ ] Application Insights shows activity

---

## Common Issues & Solutions

### Issue: Provider registration fails
**Solution:**
```powershell
# Check provider status
az provider show --namespace Microsoft.App -o json | jq .registrationState

# If "NotRegistered", wait 10 minutes and retry
# If "Registering", wait a bit longer
# If "RegisteringFailed", contact support
```

### Issue: Bicep deployment fails
**Solution:**
```powershell
# Get detailed error
az deployment group show -g $resourceGroup -n main --query properties.error

# Common causes:
# - Quota exceeded
# - Invalid location
# - Subscription limits reached
```

### Issue: Docker build fails
**Solution:**
```powershell
# Verify Docker daemon is running
docker ps

# Clean up and retry
docker system prune -a
docker build --platform linux/amd64 -f src/Yappy.Worker.App/Dockerfile -t test .
```

### Issue: ACA App won't start
**Solution:**
```powershell
# Check logs for errors
az containerapp logs show -n ca-yappypoc-worker -g $resourceGroup --tail 100

# Common causes:
# - Service Bus connection failed
# - SQL connection failed
# - Managed identity missing permissions
# - Configuration missing (env vars)
```

### Issue: SQL connection fails
**Solution:**
```powershell
# Verify managed identity has SQL access
az role assignment list -g $resourceGroup `
    --query "[?principalType=='ServicePrincipal'].{role:roleDefinitionName, principal:principalName}" `
    -o table

# Should have role: "SQL Server Contributor" or "SQL DB Data Writer"
# If missing, add it via:
# az sql server ad-admin create --server $sqlServer --resource-group $resourceGroup ...
```

---

## Cleanup (When Done Testing)

```powershell
# Option 1: Delete entire resource group
az group delete -n $resourceGroup --yes --no-wait

# Option 2: Delete specific resources only
az containerapp delete -n ca-yappypoc-worker -g $resourceGroup --yes
az servicebus namespace delete -n $sbNamespace -g $resourceGroup --yes
# etc...

# Monitor deletion
az group show -n $resourceGroup --query "properties.provisioningState" -o tsv
```

**Checklist:**
- [ ] Resource group deletion initiated
- [ ] Check Azure Portal to confirm deletion

---

## Final Sign-Off

| Item | Status | Date | Notes |
|------|--------|------|-------|
| Environment validated | ⬜ | | .NET, Docker, Azure CLI all present |
| Subscription ready | ⬜ | | Correct subscription, sufficient quota |
| Local build successful | ⬜ | | Zero compilation errors |
| Providers registered | ⬜ | | All 8 providers in "Registered" state |
| Bicep deployed | ⬜ | | All resources created successfully |
| SQL initialized | ⬜ | | Tables and indexes created |
| Docker image built & pushed | ⬜ | | Image available in ACR |
| ACA App deployed | ⬜ | | App in "Running" state |
| Logs verified | ⬜ | | No startup errors, app listening |
| Test message processed | ⬜ | | Message sent and completed successfully |
| Application Insights active | ⬜ | | Logs and telemetry received |
| **DEPLOYMENT COMPLETE** | ⬜ | | Ready for performance testing |

---

**Deployment Date:** _______________
**Completed By:** _______________
**Notes:** 
_____________________________________________________________
_____________________________________________________________

---

For more information:
- See [DEPLOYMENT_GUIDE.md](DEPLOYMENT_GUIDE.md) for detailed steps
- See [README.md](README.md) for project overview
- See [SOLUTION_SUMMARY.md](SOLUTION_SUMMARY.md) for architecture details
- See [Yappy ACA POC Implementation Test Plan.md](Yappy%20ACA%20POC%20Implementation%20Test%20Plan.md) for testing procedures
