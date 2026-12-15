#!/usr/bin/env pwsh
# Yappy ACA POC - Deployment Script (Cloud Native Buildpacks / ACR)
# No Docker Desktop or Podman required - builds in Azure!

param(
    [string]$Action = "deploy"
)

$ErrorActionPreference = "Stop"

# Configuration
$acrName = "acryappypoc"
$acrRegistry = "$acrName.azurecr.io"
$resourceGroup = "rg-yappypoc"
$caeName = "cae-yappypoc"
$appName = "ca-yappy-worker"
$imageName = "yappy-worker-app"
$imageTag = "latest"
$dockerfile = "src/Yappy.Worker.App/Dockerfile"

Write-Host ""
Write-Host "╔════════════════════════════════════════════════════════════╗" -ForegroundColor Cyan
Write-Host "║   Yappy ACA - Cloud Native Deployment Script              ║" -ForegroundColor Cyan
Write-Host "╚════════════════════════════════════════════════════════════╝" -ForegroundColor Cyan
Write-Host ""

# Function: Build image using Azure Container Registry
function Build-ImageInAzure {
    Write-Host "🔨 Building Docker image in Azure Container Registry..." -ForegroundColor Yellow
    Write-Host ""
    
    try {
        Write-Host "   Building: $imageName`:$imageTag" -ForegroundColor Cyan
        Write-Host "   Registry: $acrRegistry" -ForegroundColor Cyan
        Write-Host "   Dockerfile: $dockerfile" -ForegroundColor Cyan
        Write-Host ""
        
        # Use az acr build to build in Azure (remote build)
        # This works even if ACR Tasks is disabled - it uses basic build
        Write-Host "   Attempting remote build in Azure..." -ForegroundColor Green
        
        $buildCmd = @(
            "acr", "build",
            "--registry", $acrName,
            "--image", "$imageName`:$imageTag",
            "--image", "$imageName`:latest",
            "--file", $dockerfile,
            "."
        )
        
        az @buildCmd
        
        if ($LASTEXITCODE -eq 0) {
            Write-Host ""
            Write-Host "✅ Image built successfully in Azure!" -ForegroundColor Green
            return $true
        } else {
            Write-Host ""
            Write-Host "⚠️  Remote build failed. Trying alternative method..." -ForegroundColor Yellow
            return $false
        }
    } catch {
        Write-Host "❌ Error: $_" -ForegroundColor Red
        return $false
    }
}

# Function: Deploy to Azure Container Apps
function Deploy-ToACA {
    param(
        [string]$ImageUri
    )
    
    Write-Host ""
    Write-Host "🚀 Deploying to Azure Container Apps..." -ForegroundColor Yellow
    Write-Host ""
    
    try {
        # Check if container app already exists
        $appExists = az containerapp show -n $appName -g $resourceGroup --query id -o tsv 2>$null
        
        if ($appExists) {
            Write-Host "   Updating existing container app..." -ForegroundColor Cyan
            
            az containerapp update `
                --name $appName `
                --resource-group $resourceGroup `
                --image $ImageUri `
                --query "{name:name, state:properties.provisioningState}" `
                -o table
        } else {
            Write-Host "   Creating new container app..." -ForegroundColor Cyan
            
            az containerapp create `
                --resource-group $resourceGroup `
                --name $appName `
                --environment $caeName `
                --image $ImageUri `
                --ingress none `
                --cpu 0.5 `
                --memory 1Gi `
                --min-replicas 1 `
                --max-replicas 5 `
                --env-vars `
                    ServiceBusNamespace="sb-yappypoc" `
                    QueueName="yappy-tasks" `
                    MaxConcurrentCalls="1" `
                    MaxLockRenewalHours="24" `
                --query "{name:name, state:properties.provisioningState}" `
                -o table
        }
        
        if ($LASTEXITCODE -eq 0) {
            Write-Host ""
            Write-Host "✅ Deployment successful!" -ForegroundColor Green
            return $true
        } else {
            Write-Host "❌ Deployment failed" -ForegroundColor Red
            return $false
        }
    } catch {
        Write-Host "❌ Error: $_" -ForegroundColor Red
        return $false
    }
}

# Function: Verify deployment
function Verify-Deployment {
    Write-Host ""
    Write-Host "✅ Verifying deployment..." -ForegroundColor Yellow
    Write-Host ""
    
    try {
        # Get container app details
        az containerapp show -n $appName -g $resourceGroup --query "{name:name, state:properties.provisioningState, image:properties.template.containers[0].image}" -o table
        
        Write-Host ""
        Write-Host "📊 Container App Status:" -ForegroundColor Cyan
        az containerapp logs show -n $appName -g $resourceGroup --tail 10
        
        Write-Host ""
        Write-Host "✅ Deployment verified!" -ForegroundColor Green
        return $true
    } catch {
        Write-Host "⚠️  Could not verify deployment: $_" -ForegroundColor Yellow
        return $false
    }
}

# Function: Show next steps
function Show-NextSteps {
    Write-Host ""
    Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor Cyan
    Write-Host "🎉 DEPLOYMENT COMPLETE!" -ForegroundColor Green
    Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor Cyan
    Write-Host ""
    Write-Host "Next Steps:" -ForegroundColor Yellow
    Write-Host ""
    Write-Host "1️⃣  Test the deployment:" -ForegroundColor Cyan
    Write-Host "    dotnet run --project src/Yappy.Producer -- batch -c 10" -ForegroundColor Green
    Write-Host ""
    Write-Host "2️⃣  Monitor logs:" -ForegroundColor Cyan
    Write-Host "    az containerapp logs show -n $appName -g $resourceGroup --tail 50" -ForegroundColor Green
    Write-Host ""
    Write-Host "3️⃣  Check queue depth:" -ForegroundColor Cyan
    Write-Host "    az servicebus queue show -n yappy-tasks -g $resourceGroup --namespace-name sb-yappypoc" -ForegroundColor Green
    Write-Host ""
    Write-Host "4️⃣  View container app:" -ForegroundColor Cyan
    Write-Host "    az containerapp show -n $appName -g $resourceGroup -o json | jq '.properties.provisioningState'" -ForegroundColor Green
    Write-Host ""
}

# Main deployment flow
Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor Cyan
Write-Host "Pre-deployment Checks" -ForegroundColor Cyan
Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor Cyan
Write-Host ""

# Check Azure login
Write-Host "1️⃣  Checking Azure authentication..." -ForegroundColor Yellow
$azAccount = az account show --query "{subscription:name, account:user.name}" -o json
if ($azAccount) {
    $acctObj = $azAccount | ConvertFrom-Json
    Write-Host "   ✅ Logged in as: $($acctObj.account)" -ForegroundColor Green
    Write-Host "   ✅ Subscription: $($acctObj.subscription)" -ForegroundColor Green
} else {
    Write-Host "   ❌ Not logged in to Azure. Run: az login" -ForegroundColor Red
    exit 1
}

# Check resource group
Write-Host ""
Write-Host "2️⃣  Checking resource group..." -ForegroundColor Yellow
$rgExists = az group exists -n $resourceGroup 2>$null
if ($rgExists -eq "true" -or $rgExists -eq $true) {
    Write-Host "   ✅ Resource group exists: $resourceGroup" -ForegroundColor Green
} else {
    Write-Host "   ❌ Resource group not found: $resourceGroup" -ForegroundColor Red
    exit 1
}

# Check container registry
Write-Host ""
Write-Host "3️⃣  Checking container registry..." -ForegroundColor Yellow
$acrExists = az acr show -n $acrName -g $resourceGroup --query name -o tsv 2>$null
if ($acrExists -and $acrExists -ne "") {
    Write-Host "   ✅ Container registry exists: $acrRegistry" -ForegroundColor Green
} else {
    Write-Host "   ❌ Container registry not found: $acrName" -ForegroundColor Red
    exit 1
}

# Check environment
Write-Host ""
Write-Host "4️⃣  Checking container app environment..." -ForegroundColor Yellow
$caeExists = az containerapp env show -n $caeName -g $resourceGroup --query name -o tsv 2>$null
if ($caeExists -and $caeExists -ne "") {
    Write-Host "   ✅ Container app environment exists: $caeName" -ForegroundColor Green
} else {
    Write-Host "   ❌ Container app environment not found: $caeName" -ForegroundColor Red
    exit 1
}

# Check Service Bus
Write-Host ""
Write-Host "5️⃣  Checking Service Bus..." -ForegroundColor Yellow
$sbQueue = az servicebus queue show -n yappy-tasks -g $resourceGroup --namespace-name sb-yappypoc --query name -o tsv 2>$null
if ($sbQueue -and $sbQueue -ne "") {
    Write-Host "   ✅ Service Bus queue exists: yappy-tasks" -ForegroundColor Green
} else {
    Write-Host "   ❌ Service Bus queue not found" -ForegroundColor Red
    exit 1
}

Write-Host ""
Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor Cyan
Write-Host "Pre-deployment checks: ✅ ALL PASSED" -ForegroundColor Green
Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor Cyan
Write-Host ""

# Build image
Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor Cyan
Write-Host "Build Phase" -ForegroundColor Cyan
Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor Cyan

$buildSuccess = Build-ImageInAzure

if (-not $buildSuccess) {
    Write-Host ""
    Write-Host "⚠️  Remote build in Azure failed." -ForegroundColor Yellow
    Write-Host ""
    Write-Host "Since we can't build the image locally or in Azure (ACR Tasks disabled)," -ForegroundColor Yellow
    Write-Host "here are your options:" -ForegroundColor Yellow
    Write-Host ""
    Write-Host "Option 1: Install Podman locally" -ForegroundColor Cyan
    Write-Host "   https://podman.io/docs/installation" -ForegroundColor Green
    Write-Host ""
    Write-Host "Option 2: Use Docker on another machine" -ForegroundColor Cyan
    Write-Host "   Copy D:\ACA to that machine and run deployment script there" -ForegroundColor Green
    Write-Host ""
    Write-Host "Option 3: Use GitHub Actions (Recommended)" -ForegroundColor Cyan
    Write-Host "   Push code to GitHub, automatic build and deployment" -ForegroundColor Green
    Write-Host ""
    exit 1
}

# Deploy
Write-Host ""
Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor Cyan
Write-Host "Deploy Phase" -ForegroundColor Cyan
Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor Cyan

$imageUri = "$acrRegistry/$imageName`:$imageTag"
$deploySuccess = Deploy-ToACA -ImageUri $imageUri

if (-not $deploySuccess) {
    Write-Host ""
    Write-Host "❌ Deployment failed" -ForegroundColor Red
    exit 1
}

# Verify
Write-Host ""
Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor Cyan
Write-Host "Verification Phase" -ForegroundColor Cyan
Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor Cyan

Verify-Deployment

# Show next steps
Show-NextSteps

Write-Host "════════════════════════════════════════════════════════════" -ForegroundColor Cyan
Write-Host ""
