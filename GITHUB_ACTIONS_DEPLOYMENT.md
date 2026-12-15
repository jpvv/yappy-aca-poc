# GitHub Actions Deployment Guide - Recommended Solution

**Status**: ✅ Ready to Deploy  
**Method**: Fully Automatic CI/CD Pipeline  
**No Local Tools Needed**: GitHub Actions builds and deploys in the cloud  
**Time to Deploy**: 10 minutes setup + 5 minutes build

---

## Why GitHub Actions?

✅ **No Docker or Podman needed** - GitHub Actions has Docker built-in  
✅ **Automatic deployment** - Push code once, automatic deployment on every change  
✅ **Free tier available** - 2,000 free minutes per month  
✅ **Professional CI/CD** - Industry-standard solution  
✅ **Version control integration** - Deploy directly from your code repository  

---

## Quick Start (5 Minutes)

### Step 1: Create GitHub Repository

```bash
# Initialize git repository (if not already done)
cd D:\ACA
git init
git add .
git commit -m "Initial commit: Yappy ACA POC solution"
```

### Step 2: Create GitHub Repository Online

1. Go to: https://github.com/new
2. Repository name: `yappy-aca-poc`
3. Description: `Azure Container Apps Proof of Concept`
4. Make it **Public** or **Private** (both work)
5. Click "Create repository"

### Step 3: Connect Local to GitHub

```bash
cd D:\ACA

# Add GitHub remote
git remote add origin https://github.com/YOUR_USERNAME/yappy-aca-poc.git
git branch -M main
git push -u origin main
```

### Step 4: Set Up Azure Credentials Secret

This allows GitHub Actions to authenticate with Azure.

```bash
# Generate deployment credentials
az ad sp create-for-rbac \
    --name "yappy-aca-deployment" \
    --role contributor \
    --scopes /subscriptions/YOUR_SUBSCRIPTION_ID/resourceGroups/rg-yappypoc \
    --sdk-auth
```

Output will look like:
```json
{
  "clientId": "...",
  "clientSecret": "...",
  "subscriptionId": "...",
  "tenantId": "..."
}
```

### Step 5: Add Secrets to GitHub

1. Go to your repository: https://github.com/YOUR_USERNAME/yappy-aca-poc
2. Settings → Secrets and variables → Actions
3. Click "New repository secret"
4. Add these secrets:

| Name | Value |
|------|-------|
| `AZURE_CREDENTIALS` | Paste the entire JSON from Step 4 |
| `REGISTRY_USERNAME` | `acryappypoc` (registry name) |
| `REGISTRY_PASSWORD` | Get from: `az acr credential show -n acryappypoc --query "passwords[0].value" -o tsv` |

### Step 6: Deploy!

```bash
# Push code to trigger deployment
cd D:\ACA
git add .
git commit -m "Trigger deployment"
git push origin main
```

**GitHub Actions will automatically:**
1. Build Docker image
2. Push to Azure Container Registry
3. Deploy to Azure Container Apps
4. Verify deployment

Watch progress at: https://github.com/YOUR_USERNAME/yappy-aca-poc/actions

---

## Detailed Setup Guide

### Getting Your Subscription ID

```bash
az account show --query id -o tsv
```

### Getting ACR Credentials

```bash
# Get username (registry name)
az acr show -n acryappypoc --query name -o tsv

# Get password
az acr credential show -n acryappypoc --query "passwords[0].value" -o tsv

# Or show all credentials
az acr credential show -n acryappypoc -o table
```

### Create Deployment Credentials with Exact Scope

```bash
# Replace SUBSCRIPTION_ID with your subscription ID
SUBSCRIPTION_ID="YOUR_SUBSCRIPTION_ID"

az ad sp create-for-rbac \
    --name "yappy-aca-github-actions" \
    --role "Contributor" \
    --scopes "/subscriptions/$SUBSCRIPTION_ID/resourceGroups/rg-yappypoc" \
    --sdk-auth > github-creds.json

# Copy the contents of github-creds.json to GitHub Secret
cat github-creds.json
```

---

## GitHub Actions Workflow File

The file `.github/workflows/deploy.yml` contains:

```yaml
name: Deploy Yappy ACA

on:
  push:
    branches: [ main ]           # Deploy on every push to main
  workflow_dispatch:             # Manual trigger from GitHub UI

jobs:
  build-and-deploy:
    runs-on: ubuntu-latest

    steps:
      1. Checkout code
      2. Set up Docker
      3. Log in to ACR
      4. Build and push Docker image
      5. Log in to Azure
      6. Deploy to Container Apps
      7. Verify deployment
```

---

## Usage

### Automatic Deployment (Push to Main)

```bash
# Make changes to code
# Commit and push
git add .
git commit -m "Updated worker logic"
git push origin main

# Automatically:
# 1. GitHub Actions builds Docker image
# 2. Pushes to acryappypoc.azurecr.io
# 3. Deploys to ca-yappy-worker
# 4. Verifies deployment
```

### Manual Deployment

Go to: https://github.com/YOUR_USERNAME/yappy-aca-poc/actions
- Click "Deploy Yappy ACA"
- Click "Run workflow"
- Watch build and deployment progress

### View Deployment Status

1. Go to Actions tab: https://github.com/YOUR_USERNAME/yappy-aca-poc/actions
2. Click the latest workflow run
3. See real-time build and deployment logs
4. Check deployment summary

---

## Testing After Deployment

### 1. Check Container App Status

```bash
az containerapp show -n ca-yappy-worker -g rg-yappypoc \
    --query "{name:name, state:properties.provisioningState, replicas:properties.template.scale.minReplicas}" -o table
```

### 2. View Application Logs

```bash
az containerapp logs show -n ca-yappy-worker -g rg-yappypoc --tail 50
```

### 3. Send Test Messages

```bash
cd D:\ACA
dotnet run --project src/Yappy.Producer -- batch -c 10 --delay 100
```

### 4. Monitor Queue Depth

```bash
az servicebus queue show -n yappy-tasks -g rg-yappypoc --namespace-name sb-yappypoc \
    --query "{name:name, activeMessages:properties.messageCount, deadLetterMessages:properties.deadLetterMessageCount}"
```

---

## Workflow Details

### Trigger Events

Deployment happens automatically when:
- ✅ Code pushed to `main` branch
- ✅ Manual trigger from GitHub Actions UI
- ✅ (Optional) Pull request to main

### Build Steps

```
Push to GitHub
       ↓
Checkout code
       ↓
Set up Docker Buildx
       ↓
Login to Azure Container Registry
       ↓
Build Docker image (src/Yappy.Worker.App/Dockerfile)
       ↓
Push image to acryappypoc.azurecr.io
       ↓
Login to Azure
       ↓
Create/Update Container App
       ↓
Verify deployment
       ↓
Show summary
```

### Configuration Environment Variables

The workflow sets these for the Container App:
```
ServiceBusNamespace: sb-yappypoc
QueueName: yappy-tasks
MaxConcurrentCalls: 1
MaxLockRenewalHours: 24
```

Modify in `.github/workflows/deploy.yml` if needed.

---

## Troubleshooting

### "Authentication failed"

**Problem**: Secret values incorrect

**Solution**:
```bash
# Regenerate credentials
az ad sp create-for-rbac --name "yappy-aca-github-actions" ...

# Update secrets in GitHub
# Settings → Secrets → Update AZURE_CREDENTIALS
```

### "Image push failed"

**Problem**: ACR credentials wrong

**Solution**:
```bash
# Verify registry exists
az acr show -n acryappypoc

# Get correct credentials
az acr credential show -n acryappypoc -o table

# Update GitHub secrets
# REGISTRY_USERNAME: acryappypoc
# REGISTRY_PASSWORD: (from credential show)
```

### "Container app deployment failed"

**Problem**: Environment or permissions issue

**Solution**:
```bash
# Check container app environment exists
az containerapp env show -n cae-yappypoc -g rg-yappypoc

# Check managed identity has permissions
az identity show -n id-yappypoc-worker -g rg-yappypoc

# View build logs in GitHub Actions
# Check Azure CLI output for exact error
```

### "Workflow doesn't run"

**Problem**: Trigger not working

**Solution**:
1. Check `.github/workflows/deploy.yml` is committed
2. Check it's on the `main` branch
3. Manual trigger: Actions tab → Deploy Yappy ACA → Run workflow

---

## Monitoring Deployments

### Real-Time Build Progress

1. Go to: https://github.com/YOUR_USERNAME/yappy-aca-poc/actions
2. Click the running workflow
3. Watch build steps in real-time
4. See deployment status and logs

### Post-Deployment Monitoring

```bash
# Watch logs as they appear
az containerapp logs show -n ca-yappy-worker -g rg-yappypoc --follow

# Get deployment history
az containerapp revision list -n ca-yappy-worker -g rg-yappypoc -o table

# Check resource usage
az containerapp show -n ca-yappy-worker -g rg-yappypoc \
    --query 'properties.template.{cpu:containers[0].resources.cpu, memory:containers[0].resources.memory}' -o table
```

---

## Cost Considerations

### GitHub Actions Free Tier

- ✅ **2,000 minutes/month** - More than enough for this project
- ✅ Each build: ~3-5 minutes
- ✅ 2,000 ÷ 5 = **400 builds per month**
- ✅ That's **13 builds per day** - plenty!

### Azure Container Apps

- ✅ **Free tier available** for small workloads
- ✅ Pay per execution (very cheap)
- ✅ Auto-scales based on queue depth (via KEDA)

---

## Next Steps

1. ✅ Create GitHub repository
2. ✅ Generate Azure credentials
3. ✅ Add secrets to GitHub
4. ✅ Push code to main branch
5. ✅ Watch automatic deployment in GitHub Actions
6. ✅ Test with producer CLI
7. ✅ Monitor logs and metrics

---

## Commands Reference

### Git Setup

```bash
cd D:\ACA
git init
git add .
git commit -m "Initial commit"
git remote add origin https://github.com/YOUR_USERNAME/yappy-aca-poc.git
git branch -M main
git push -u origin main
```

### Azure Credentials

```bash
# Generate credentials
az ad sp create-for-rbac --name "yappy-aca-github-actions" --role contributor --sdk-auth

# Get subscription ID
az account show --query id -o tsv
```

### ACR Credentials

```bash
# Get registry username
az acr show -n acryappypoc --query name -o tsv

# Get registry password
az acr credential show -n acryappypoc --query "passwords[0].value" -o tsv
```

### Deployment Monitoring

```bash
# View deployment status
az containerapp show -n ca-yappy-worker -g rg-yappypoc -o table

# View logs
az containerapp logs show -n ca-yappy-worker -g rg-yappypoc --tail 50

# View revisions
az containerapp revision list -n ca-yappy-worker -g rg-yappypoc -o table
```

---

**Version**: 1.0.0  
**Last Updated**: December 15, 2024  
**Status**: Ready to Deploy
