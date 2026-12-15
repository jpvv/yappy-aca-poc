# Yappy ACA POC Deployment Script (PowerShell)
# Run this script to deploy the full solution to Azure

param(
    [string]$SubscriptionId,
    [string]$ResourceGroup = "rg-yappypoc",
    [string]$Location = "eastus",
    [string]$Prefix = "yappypoc",
    [string]$Environment = "poc",
    [string]$ImageTag = "latest"
)

$ErrorActionPreference = "Stop"

Write-Host "=== Yappy ACA POC Deployment ===" -ForegroundColor Green

# Check prerequisites
Write-Host "Checking prerequisites..." -ForegroundColor Yellow

try {
    az --version | Out-Null
} catch {
    Write-Error "Azure CLI not found. Please install it first."
    exit 1
}

try {
    dotnet --version | Out-Null
} catch {
    Write-Error ".NET SDK not found. Please install it first."
    exit 1
}

# Set subscription if provided
if ($SubscriptionId) {
    Write-Host "Setting subscription to $SubscriptionId..." -ForegroundColor Yellow
    az account set --subscription $SubscriptionId
}

# Register providers
Write-Host "Registering resource providers..." -ForegroundColor Yellow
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

foreach ($ns in $providers) {
    az provider register --namespace $ns --no-wait
}

# Create resource group
Write-Host "Creating resource group $ResourceGroup..." -ForegroundColor Yellow
az group create -n $ResourceGroup -l $Location --output none

# Deploy infrastructure
Write-Host "Deploying infrastructure with Bicep..." -ForegroundColor Yellow
$deployOutput = az deployment group create `
    -g $ResourceGroup `
    -f infra/main.bicep `
    --parameters prefix=$Prefix location=$Location environment=$Environment `
    --query 'properties.outputs' `
    -o json | ConvertFrom-Json

$acrUrl = $deployOutput.containerRegistryUrl.value
$sbNamespace = $deployOutput.serviceBusNamespace.value
$sqlServer = $deployOutput.sqlServerName.value
$sqlDb = $deployOutput.sqlDatabaseName.value
$storageAccount = $deployOutput.storageAccountName.value
$identityId = $deployOutput.managedIdentityId.value
$lawName = $deployOutput.logAnalyticsWorkspaceName.value

Write-Host "Infrastructure deployed successfully" -ForegroundColor Green
Write-Host "ACR URL: $acrUrl"
Write-Host "Service Bus: $sbNamespace"
Write-Host "SQL Server: $sqlServer"

# Build and test solution
Write-Host "Building solution..." -ForegroundColor Yellow
dotnet restore
dotnet build -c Release
dotnet test -c Release --no-build

# Build Docker images
Write-Host "Building Docker images..." -ForegroundColor Yellow
$acrName = $acrUrl.Split('.')[0]
az acr login -n $acrName

$gitTag = (git rev-parse --short HEAD)
$imageTag = if ($ImageTag -eq "latest") { $gitTag } else { $ImageTag }

Write-Host "Building and pushing yappy-worker-app:$imageTag..." -ForegroundColor Yellow
docker build --platform linux/amd64 `
    -f src/Yappy.Worker.App/Dockerfile `
    -t "$acrUrl/yappy-worker-app:$imageTag" .

docker push "$acrUrl/yappy-worker-app:$imageTag"

Write-Host "Deployment completed successfully!" -ForegroundColor Green
Write-Host ""
Write-Host "Deployment Summary:" -ForegroundColor Cyan
Write-Host "- Resource Group: $ResourceGroup"
Write-Host "- ACR: $acrUrl"
Write-Host "- Service Bus: $sbNamespace.servicebus.windows.net"
Write-Host "- SQL Server: $sqlServer.database.windows.net"
Write-Host "- Storage Account: $storageAccount"
Write-Host "- Log Analytics: $lawName"
Write-Host "- Image: $acrUrl/yappy-worker-app:$imageTag"
Write-Host ""
Write-Host "Next steps:" -ForegroundColor Yellow
Write-Host "1. Configure environment variables for ACA deployments"
Write-Host "2. Deploy ACA App and Job using the pushed image"
Write-Host "3. Run tests: .\deploy\scripts\run-tests.ps1"
Write-Host "4. Collect evidence: .\deploy\scripts\collect-evidence.ps1"
Write-Host "5. Cleanup: az group delete -n $ResourceGroup --yes --no-wait"
