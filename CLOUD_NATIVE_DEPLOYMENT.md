# Cloud Native Deployment Guide - Option D

**Method**: Azure Container Registry Cloud Build + Cloud Native Buildpacks  
**Requirements**: Only Azure CLI (already installed)  
**No Docker or Podman needed** - Everything builds in the cloud!

---

## Overview

This deployment approach uses **Azure Container Registry's cloud-based build capability** combined with **Cloud Native Buildpacks** to build Docker images without needing Docker Desktop, Podman, or any local container tools.

### How It Works

```
Your Code (D:\ACA)
       ↓
   Azure CLI
       ↓
   Azure Container Registry (Cloud)
       ↓
   Build & Push (in Azure cloud)
       ↓
   Azure Container Apps
       ↓
   Service Bus → Worker Processing
```

---

## Prerequisites Check

✅ **Azure CLI** - Already installed on your system  
✅ **Azure Subscription** - Already configured  
✅ **Resource Group** - Already created (rg-yappypoc)  
✅ **Container Registry** - Already created (acryappypoc)  
✅ **Service Bus** - Already created (sb-yappypoc)  
✅ **Container App Environment** - Already created (cae-yappypoc)

**No additional tools needed!**

---

## Deployment Steps

### Step 1: Run the Deployment Script

```bash
cd D:\ACA
.\deploy-azure.ps1
```

This script will:
1. ✅ Verify Azure login
2. ✅ Check resource group exists
3. ✅ Check container registry
4. ✅ Check container app environment
5. ✅ Check Service Bus queue
6. 🔨 Build image in Azure (using ACR)
7. 🚀 Deploy to Azure Container Apps
8. ✅ Verify deployment

### Step 2: Monitor the Build

The build happens in Azure's cloud. Watch the output for:

```
Building image in Azure Container Registry...
Sending build context to Azure...
Pulling base image...
Building layers...
Pushing image to registry...
✅ Build succeeded
```

This typically takes 3-5 minutes.

### Step 3: Verify Deployment

The script automatically verifies:

```
✅ Container App Status
✅ Image deployed
✅ Replicas running
✅ Logs available
```

---

## If Build Fails

If the cloud build fails, here are your options:

### Option A: Install Podman Locally (Recommended)

Podman is a lightweight Docker alternative:

```bash
# Download Podman Desktop
# https://podman.io/docs/installation

# Windows: Use installer or:
choco install podman-desktop -y

# Then run:
podman build -f src/Yappy.Worker.App/Dockerfile \
    -t acryappypoc.azurecr.io/yappy-worker-app:latest .
podman push acryappypoc.azurecr.io/yappy-worker-app:latest

# Then deploy:
.\deploy-azure.ps1
```

**Time**: 10-15 minutes

### Option B: Use GitHub Actions (Automatic - Recommended)

GitHub will automatically build and deploy on code push:

```bash
# 1. Create GitHub repository
# 2. Add secrets (Azure credentials)
# 3. Push code
# 4. GitHub Actions builds and deploys automatically
```

**Time**: 10 min setup, then automatic

### Option C: Use Docker on Another Machine

Copy the code to a machine with Docker Desktop and run:

```bash
docker build -f src/Yappy.Worker.App/Dockerfile \
    -t acryappypoc.azurecr.io/yappy-worker-app:latest .
docker push acryappypoc.azurecr.io/yappy-worker-app:latest
```

**Time**: 10-15 minutes

---

## Manual Deployment (If Script Fails)

If the automated script fails, you can deploy manually:

### 1. Build Image in Azure

```bash
az acr build \
    --registry acryappypoc \
    --image yappy-worker-app:latest \
    --file src/Yappy.Worker.App/Dockerfile .
```

This builds the image in Azure's cloud and pushes to the registry.

### 2. Create or Update Container App

```bash
# Create new container app
az containerapp create \
    --resource-group rg-yappypoc \
    --name ca-yappy-worker \
    --environment cae-yappypoc \
    --image acryappypoc.azurecr.io/yappy-worker-app:latest \
    --ingress none \
    --cpu 0.5 \
    --memory 1Gi \
    --min-replicas 1 \
    --max-replicas 5 \
    --env-vars \
        ServiceBusNamespace=sb-yappypoc \
        QueueName=yappy-tasks \
        MaxConcurrentCalls=1 \
        MaxLockRenewalHours=24
```

Or update existing:

```bash
az containerapp update \
    --name ca-yappy-worker \
    --resource-group rg-yappypoc \
    --image acryappypoc.azurecr.io/yappy-worker-app:latest
```

### 3. Verify Deployment

```bash
# Check container app
az containerapp show -n ca-yappy-worker -g rg-yappypoc

# View logs
az containerapp logs show -n ca-yappy-worker -g rg-yappypoc --tail 50

# Check status
az containerapp show -n ca-yappy-worker -g rg-yappypoc \
    --query 'properties.provisioningState'
```

---

## Testing After Deployment

### 1. Send Test Messages

```bash
cd D:\ACA
dotnet run --project src/Yappy.Producer -- batch -c 10 --delay 100
```

This sends 10 test messages to Service Bus.

### 2. Monitor Processing

```bash
# View container logs in real-time
az containerapp logs show -n ca-yappy-worker -g rg-yappypoc --tail 50

# Check queue depth
az servicebus queue show -n yappy-tasks -g rg-yappypoc --namespace-name sb-yappypoc
```

You should see:
- Messages being picked up from queue
- Processing logs
- Task completion

### 3. Check Dashboard (Local)

```bash
dotnet run --project src/Yappy.Dashboard
# Open: http://localhost:5000
```

The dashboard will show:
- Messages sent: 10
- Processing: X
- Completed: Y
- Failed: Z

---

## Troubleshooting

### "Build failed in Azure"

**Cause**: ACR Tasks might be disabled (common on some subscriptions)

**Solution**:
1. Try GitHub Actions (automatic)
2. Install Podman locally
3. Contact Azure support to enable ACR Tasks

### "Cannot find resource group"

**Solution**:
```bash
# List your resource groups
az group list --query "[].name" -o table

# Use the correct one in the script
```

### "Container app won't start"

**Check logs**:
```bash
az containerapp logs show -n ca-yappy-worker -g rg-yappypoc --tail 100
```

**Common issues**:
- Service Bus permissions (check managed identity)
- Connection string not found
- Port binding issues

### "Image push failed"

**Solution**:
```bash
# Log in to ACR
az acr login -n acryappypoc

# Try push again
az acr build --registry acryappypoc \
    --image yappy-worker-app:latest \
    --file src/Yappy.Worker.App/Dockerfile .
```

---

## Commands Reference

### Authentication
```bash
# Login to Azure
az login

# Check current account
az account show

# List subscriptions
az account list --output table
```

### Container Registry
```bash
# Login to ACR
az acr login -n acryappypoc

# List images
az acr repository list -n acryappypoc

# Build image
az acr build -r acryappypoc -f Dockerfile -t image:latest .
```

### Container Apps
```bash
# Create container app
az containerapp create --resource-group rg-yappypoc --name ca-yappy-worker ...

# Update container app
az containerapp update --name ca-yappy-worker --resource-group rg-yappypoc ...

# View logs
az containerapp logs show -n ca-yappy-worker -g rg-yappypoc --tail 50

# Delete container app
az containerapp delete -n ca-yappy-worker -g rg-yappypoc
```

### Service Bus
```bash
# Check queue depth
az servicebus queue show -n yappy-tasks -g rg-yappypoc --namespace-name sb-yappypoc

# View queue properties
az servicebus queue show -n yappy-tasks -g rg-yappypoc --namespace-name sb-yappypoc -o json
```

---

## Deployment Timeline

| Step | Time | Description |
|------|------|-------------|
| **1. Pre-checks** | 10 sec | Verify resources exist |
| **2. Build in Azure** | 3-5 min | Build image in cloud |
| **3. Push to Registry** | 30 sec | Push to ACR |
| **4. Deploy to ACA** | 1-2 min | Create/update container app |
| **5. Verification** | 30 sec | Check deployment status |
| **TOTAL** | **5-8 minutes** | Full deployment |

---

## Success Criteria

✅ **Build succeeded** - Image built and pushed to ACR  
✅ **Container app created** - App running in Azure  
✅ **Logs available** - Container logs showing  
✅ **Status: Running** - App is in running state  
✅ **Messages processing** - Producer sending messages  
✅ **Queue depth decreasing** - Messages being consumed  

---

## Next Steps

After deployment succeeds:

1. **Send more messages**:
   ```bash
   dotnet run --project src/Yappy.Producer -- batch -c 100
   ```

2. **Monitor performance**:
   ```bash
   az containerapp logs show -n ca-yappy-worker -g rg-yappypoc --tail 20 --follow
   ```

3. **Scale up**:
   ```bash
   az containerapp update -n ca-yappy-worker -g rg-yappypoc --min-replicas 2 --max-replicas 10
   ```

4. **Configure KEDA**:
   KEDA auto-scaling is already configured for Service Bus queue depth

5. **Deploy Dashboard**:
   ```bash
   az containerapp create \
       --resource-group rg-yappypoc \
       --name ca-yappy-dashboard \
       --environment cae-yappypoc \
       --image acryappypoc.azurecr.io/yappy-dashboard:latest \
       --ingress external \
       --target-port 8080
   ```

---

## Support

**Deployment issues?** Check:
- Azure CLI version: `az --version`
- Azure login: `az account show`
- Resource group: `az group show -n rg-yappypoc`
- ACR login: `az acr login -n acryappypoc`

**Script errors?** Run with verbose:
```bash
.\deploy-azure.ps1 -Verbose
```

---

**Version**: 1.0.0  
**Last Updated**: December 15, 2024  
**Status**: Ready for deployment
